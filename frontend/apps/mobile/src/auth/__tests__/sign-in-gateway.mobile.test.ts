import { createHash, randomBytes } from "node:crypto";
import { describe, expect, it, vi } from "vitest";
import { base64Url, createFlowTracker } from "../native-sign-in";
import { createMobileRuntime } from "@notrelix/runtime-mobile";
import {
  createSignInGateway,
  failureOf,
  SignInError,
} from "../sign-in-gateway";

const ENV = {
  mode: "test",
  apiUrl: "https://api.mobile.test",
  realtimeUrl: "wss://rt.mobile.test",
  appUrl: "https://app.mobile.test",
} as const;

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status });
const problem = (errorCode: string, status: number) =>
  json({ errorCode }, status);

const session = {
  accessToken: "access-1",
  refreshToken: "refresh-1",
  user: { id: "u1", email: "an@congty.vn", name: "An" },
};
const rows = [
  { id: "w1", name: "Minh An Group", memberCount: 128 },
  { id: "w2", name: "Minh An Retail" },
];

/** A scripted API: the first matching route answers; every request is recorded. */
function backend(routes: Record<string, () => Response>) {
  const seen: { url: string; init: RequestInit }[] = [];
  const fetchImpl = vi.fn(async (url: string, init: RequestInit) => {
    const path = url.replace(ENV.apiUrl, "");
    seen.push({ url: path, init });
    const route = routes[path];
    if (!route) throw new Error(`unexpected ${path}`);
    return route();
  });
  const runtime = createMobileRuntime(ENV, {
    fetchImpl: fetchImpl as unknown as typeof fetch,
    createRealtimeClient: () => ({}) as never,
  });
  return { runtime, seen, gateway: createSignInGateway(runtime) };
}

describe("sign-in gateway over the real client and session store", () => {
  it("a password sign-in without a second step opens the session and lists the workspaces", async () => {
    const { gateway, runtime, seen } = backend({
      "/auth/login": () => json(session),
      "/workspaces": () => json(rows),
    });

    const result = await gateway.signIn("an@congty.vn", "matkhau-dai");

    expect(result.requiresCode).toBe(false);
    expect(result.workspaces).toEqual([
      { id: "w1", name: "Minh An Group", memberCount: 128 },
      { id: "w2", name: "Minh An Retail", memberCount: null },
    ]);
    expect(runtime.session.getSnapshot().status).toBe("signedIn");
    expect(runtime.session.getAccessToken()).toBe("access-1");
    // The login asks for tokens in the body, sends no cookie and no CSRF token.
    const login = seen[0]!;
    expect(login.init.headers).toMatchObject({ "X-Notrelix-Client": "mobile" });
    expect(login.init.headers).not.toHaveProperty("X-CSRF-Token");
    expect(login.init.credentials).toBe("omit");
    // The workspace list is read with the new bearer.
    expect(seen[1]!.init.headers).toMatchObject({
      Authorization: "Bearer access-1",
    });
  });

  it("a second step keeps the session closed until the code is verified", async () => {
    const { gateway, runtime, seen } = backend({
      "/auth/login": () =>
        json({
          mfaRequired: true,
          mfaChallengeToken: "challenge-1",
          mfaMethod: "totp",
        }),
      "/auth/mfa/verify": () => json(session),
      "/workspaces": () => json(rows),
    });

    const first = await gateway.signIn("an@congty.vn", "matkhau-dai");
    expect(first.requiresCode).toBe(true);
    expect(runtime.session.getSnapshot().status).not.toBe("signedIn");

    const second = await gateway.verifyCode({
      code: "123456",
      recovery: false,
    });
    expect(second.workspaces).toHaveLength(2);
    expect(runtime.session.getSnapshot().status).toBe("signedIn");
    expect(
      JSON.parse(
        String(seen.find((r) => r.url === "/auth/mfa/verify")!.init.body),
      ),
    ).toEqual({
      challengeToken: "challenge-1",
      code: "123456",
    });
  });

  it("a code without a password step first reports the challenge as expired", async () => {
    const { gateway } = backend({});
    await expect(
      gateway.verifyCode({ code: "123456", recovery: false }),
    ).rejects.toMatchObject({
      failure: "challenge_expired",
    });
  });

  it.each([
    [
      "wrong password",
      () => problem("identity.auth.invalid-credentials", 401),
      "invalid_credentials",
    ],
    [
      "throttled",
      () => problem("identity.auth.too-many-attempts", 429),
      "locked",
    ],
    [
      "email not confirmed",
      () => problem("auth.email_not_confirmed", 403),
      "email_unconfirmed",
    ],
    [
      "company sign-in only",
      () => problem("identity.auth.sso-required", 403),
      "sso_required",
    ],
    ["server fault", () => json({}, 500), "server"],
  ] as const)(
    "%s maps to %s on the password step",
    async (_name, answer, failure) => {
      const { gateway, runtime } = backend({ "/auth/login": answer });
      await expect(gateway.signIn("an@congty.vn", "x")).rejects.toMatchObject({
        failure,
      });
      expect(runtime.session.getSnapshot().status).not.toBe("signedIn");
    },
  );

  it("a refused login does not try to refresh a session that does not exist", async () => {
    const { gateway, seen } = backend({
      "/auth/login": () => problem("identity.auth.invalid-credentials", 401),
    });
    await expect(gateway.signIn("an@congty.vn", "x")).rejects.toBeInstanceOf(
      SignInError,
    );
    expect(seen.map((r) => r.url)).toEqual(["/auth/login"]);
  });

  it("a wrong code stays a code failure", async () => {
    const { gateway } = backend({
      "/auth/login": () => json({ mfaRequired: true, mfaChallengeToken: "c" }),
      "/auth/mfa/verify": () => problem("identity.mfa.invalid-code", 400),
    });
    await gateway.signIn("an@congty.vn", "matkhau-dai");
    await expect(
      gateway.verifyCode({ code: "000000", recovery: false }),
    ).rejects.toMatchObject({
      failure: "invalid_code",
    });
  });

  it("an Account that requires two-step verification the person lacks is told to set it up on the web", async () => {
    const { gateway } = backend({
      "/auth/login": () =>
        json({ mfaEnrollmentRequired: true, mfaEnrollmentToken: "e" }),
    });
    await expect(
      gateway.signIn("an@congty.vn", "matkhau-dai"),
    ).rejects.toMatchObject({
      failure: "enroll_required",
    });
  });

  it("an answer without tokens is refused rather than opening a half session", async () => {
    const { gateway, runtime } = backend({
      "/auth/login": () => json({ user: session.user }),
    });
    await expect(
      gateway.signIn("an@congty.vn", "matkhau-dai"),
    ).rejects.toMatchObject({
      failure: "server",
    });
    expect(runtime.session.getSnapshot().status).not.toBe("signedIn");
  });

  it("no connection reads as network", async () => {
    const runtime = createMobileRuntime(ENV, {
      fetchImpl: (async () => {
        throw new TypeError("Network request failed");
      }) as unknown as typeof fetch,
      createRealtimeClient: () => ({}) as never,
    });
    await expect(
      createSignInGateway(runtime).identify("an@congty.vn"),
    ).rejects.toMatchObject({
      failure: "network",
    });
  });

  it("identify sends an SSO email to the company provider", async () => {
    const { gateway } = backend({
      "/auth/identify": () =>
        json({
          method: "sso",
          sso: { orgName: "Minh An", provider: "entra", enforced: true },
        }),
    });
    await expect(gateway.identify("an@minhan.vn")).rejects.toMatchObject({
      failure: "sso_required",
    });
  });

  it("sign-out wipes the session and tells the server", async () => {
    const { gateway, runtime, seen } = backend({
      "/auth/login": () => json(session),
      "/workspaces": () => json(rows),
      "/auth/logout": () => new Response(null, { status: 204 }),
    });
    await gateway.signIn("an@congty.vn", "matkhau-dai");
    await gateway.signOut();
    expect(runtime.session.getSnapshot()).toMatchObject({
      status: "signedOut",
      reason: "signed-out",
    });
    expect(seen.at(-1)!.url).toBe("/auth/logout");
  });

  it("failureOf reads an unknown error as a server fault", () => {
    expect(failureOf(new Error("boom"))).toBe("server");
  });
});

describe("provider and company sign-in through the browser", () => {
  const RETURN = "notrelix://auth/callback";
  const VERIFIER_LIKE = /^[A-Za-z0-9_-]{43}$/;

  /** A phone whose browser answers with `link(flowId)`; nothing is real but the gateway. */
  function phone(
    routes: Record<string, () => Response>,
    browser: (flowId: string, url: string) => string | null | "hang",
    timer = fakeTimer(),
    rng: (count: number) => Uint8Array = (count) =>
      new Uint8Array(randomBytes(count)),
  ) {
    const opened: string[] = [];
    let dismissed = 0;
    let flowCounter = 0;
    const all = {
      "/auth/oauth/github/start": () => {
        flowCounter += 1;
        return json({
          authorizeUrl: `https://api.mobile.test/confirm/f${flowCounter}`,
          flowId: `f${flowCounter}`,
        });
      },
      ...routes,
    };
    const { runtime, seen } = backend(all);
    const platform = {
      crypto: {
        randomBytes: rng,
        sha256Base64: async (text: string) =>
          createHash("sha256").update(text).digest("base64"),
      },
      openAuthSession: async (url: string, returnUri: string) => {
        expect(returnUri).toBe(RETURN);
        opened.push(url);
        const answer = browser(url.split("/").at(-1)!, url);
        return answer === "hang"
          ? new Promise<string | null>(() => {})
          : answer;
      },
      dismissAuthSession: () => void (dismissed += 1),
    };
    return {
      runtime,
      seen,
      opened,
      timer,
      dismissed: () => dismissed,
      gateway: createSignInGateway(
        runtime,
        platform,
        createFlowTracker({ schedule: timer.schedule }),
      ),
    };
  }

  function fakeTimer() {
    let run: (() => void) | null = null;
    return {
      schedule: (fn: () => void) => {
        run = fn;
        return () => void (run = null);
      },
      fire: () => run?.(),
    };
  }

  it("starts with the challenge only, trades the code with the verifier, and opens the session", async () => {
    const { gateway, runtime, seen, opened } = phone(
      {
        "/auth/native/exchange": () => json(session),
        "/workspaces": () => json(rows),
      },
      (flow) => `${RETURN}?code=one-time&flow=${flow}`,
    );

    const result = await gateway.signInWithProvider("github", "");

    expect(result).toMatchObject({ requiresCode: false });
    expect(runtime.session.getSnapshot().status).toBe("signedIn");
    expect(opened).toEqual(["https://api.mobile.test/confirm/f1"]);
    const start = seen[0]!;
    expect(start.url).toBe("/auth/oauth/github/start");
    expect(start.init.headers).toMatchObject({ "X-Notrelix-Client": "mobile" });
    const startBody = JSON.parse(String(start.init.body));
    expect(startBody).toEqual({
      codeChallenge: expect.stringMatching(VERIFIER_LIKE),
      returnUri: RETURN,
    });
    const exchange = seen.find((r) => r.url === "/auth/native/exchange")!;
    expect(exchange.init.headers).toMatchObject({
      "X-Notrelix-Client": "mobile",
    });
    const exchangeBody = JSON.parse(String(exchange.init.body));
    expect(exchangeBody.code).toBe("one-time");
    // The challenge the start got is the S256 of the verifier the exchange got.
    expect(
      createHash("sha256")
        .update(exchangeBody.codeVerifier)
        .digest("base64url"),
    ).toBe(startBody.codeChallenge);
    // The verifier is in no request but the exchange.
    expect(
      seen
        .filter((r) => r !== exchange)
        .some((r) => JSON.stringify(r).includes(exchangeBody.codeVerifier)),
    ).toBe(false);
  });

  it("starts the company sign-in with the email", async () => {
    const { gateway, seen } = phone(
      {
        "/auth/sso/start": () =>
          json({
            authorizeUrl: "https://api.mobile.test/confirm/s1",
            flowId: "s1",
          }),
        "/auth/native/exchange": () => json(session),
        "/workspaces": () => json(rows),
      },
      () => `${RETURN}?code=c&flow=s1`,
    );
    await gateway.signInWithProvider("sso", "an@minhan.vn");
    expect(JSON.parse(String(seen[0]!.init.body))).toMatchObject({
      email: "an@minhan.vn",
      returnUri: RETURN,
    });
  });

  it("an exchange that needs the second step keeps the session closed until the code", async () => {
    const { gateway, runtime, seen } = phone(
      {
        "/auth/native/exchange": () =>
          json({ mfaRequired: true, mfaChallengeToken: "challenge-9" }),
        "/auth/mfa/verify": () => json(session),
        "/workspaces": () => json(rows),
      },
      (flow) => `${RETURN}?code=c&flow=${flow}`,
    );
    const first = await gateway.signInWithProvider("github", "");
    expect(first).toEqual({ requiresCode: true, workspaces: [] });
    expect(runtime.session.getSnapshot().status).not.toBe("signedIn");
    await gateway.verifyCode({ code: "123456", recovery: false });
    expect(runtime.session.getSnapshot().status).toBe("signedIn");
    expect(
      JSON.parse(
        String(seen.find((r) => r.url === "/auth/mfa/verify")!.init.body),
      ),
    ).toEqual({ challengeToken: "challenge-9", code: "123456" });
  });

  it("a callback for another flow trades nothing", async () => {
    const { gateway, seen } = phone({}, () => `${RETURN}?code=evil&flow=other`);
    await expect(
      gateway.signInWithProvider("github", ""),
    ).rejects.toMatchObject({
      failure: "provider:providerFailed",
    });
    expect(seen.map((r) => r.url)).toEqual(["/auth/oauth/github/start"]);
  });

  it("closing the browser ends quietly and nothing is traded", async () => {
    const { gateway, seen } = phone({}, () => null);
    await expect(gateway.signInWithProvider("github", "")).resolves.toBeNull();
    expect(seen.map((r) => r.url)).toEqual(["/auth/oauth/github/start"]);
  });

  it("Huỷ on the confirmation page comes back as the cancelled code", async () => {
    const { gateway } = phone(
      {},
      (flow) => `${RETURN}?error=identity.native.cancelled&flow=${flow}`,
    );
    await expect(
      gateway.signInWithProvider("github", ""),
    ).rejects.toMatchObject({
      failure: "provider:providerDenied",
    });
  });

  it("a Microsoft identity that is not linked says so", async () => {
    const { gateway } = phone(
      {
        "/auth/oauth/microsoft/start": () =>
          json({
            authorizeUrl: "https://api.mobile.test/confirm/m1",
            flowId: "m1",
          }),
      },
      () => `${RETURN}?error=identity.oauth.not-linked&flow=m1`,
    );
    await expect(
      gateway.signInWithProvider("microsoft", ""),
    ).rejects.toMatchObject({
      failure: "provider:providerNotLinked",
    });
  });

  it("an unknown error code reads as a plain provider failure", async () => {
    const { gateway } = phone(
      {},
      (flow) => `${RETURN}?error=identity.oauth.weird&flow=${flow}`,
    );
    await expect(
      gateway.signInWithProvider("github", ""),
    ).rejects.toMatchObject({
      failure: "provider:providerFailed",
    });
  });

  it.each([
    [
      "a provider that is switched off",
      404,
      "identity.oauth.provider-unavailable",
      "provider:providerUnavailable",
    ],
    [
      "a company address that cannot sign in",
      404,
      "identity.sso.unavailable",
      "provider:ssoUnavailable",
    ],
  ] as const)("%s on the start", async (_name, status, code, failure) => {
    const { gateway, opened } = phone(
      { "/auth/oauth/github/start": () => problem(code, status) },
      () => null,
    );
    await expect(
      gateway.signInWithProvider("github", ""),
    ).rejects.toMatchObject({ failure });
    expect(opened).toEqual([]);
  });

  it.each([
    ["identity.native.code-invalid", "provider:providerExpired"],
    ["identity.native.verifier-invalid", "provider:providerFailed"],
    ["identity.native.client-mismatch", "provider:providerFailed"],
    ["identity.native.invalid-request", "provider:providerFailed"],
  ] as const)(
    "an exchange refused with %s says %s and opens no session",
    async (code, failure) => {
      const { gateway, runtime } = phone(
        { "/auth/native/exchange": () => problem(code, 401) },
        (flow) => `${RETURN}?code=c&flow=${flow}`,
      );
      await expect(
        gateway.signInWithProvider("github", ""),
      ).rejects.toMatchObject({ failure });
      expect(runtime.session.getSnapshot().status).not.toBe("signedIn");
    },
  );

  it("a flow that runs out of time closes the browser and says it took too long", async () => {
    const timer = fakeTimer();
    const { gateway, dismissed, seen } = phone({}, () => "hang", timer);
    const pending = gateway.signInWithProvider("github", "");
    await vi.waitFor(() => expect(seen).toHaveLength(1));
    await Promise.resolve();
    timer.fire();
    await expect(pending).rejects.toMatchObject({
      failure: "provider:providerExpired",
    });
    expect(dismissed()).toBe(1);
  });

  it("never writes the verifier to the console", async () => {
    const lines: string[] = [];
    const spies = (["log", "info", "warn", "error", "debug"] as const).map(
      (level) =>
        vi
          .spyOn(console, level)
          .mockImplementation(
            (...args) => void lines.push(args.map(String).join(" ")),
          ),
    );
    try {
      const bytes = new Uint8Array(32).fill(7);
      const verifier = base64Url(bytes);
      const { gateway } = phone(
        {
          "/auth/native/exchange": () =>
            problem("identity.native.verifier-invalid", 401),
        },
        (flow) => `${RETURN}?code=c&flow=${flow}`,
        fakeTimer(),
        () => bytes,
      );
      await gateway.signInWithProvider("github", "").catch(() => {});
      expect(lines.length).toBeGreaterThan(0);
      expect(lines.join("\n")).not.toContain(verifier);
    } finally {
      spies.forEach((spy) => spy.mockRestore());
    }
  });
});
