import { describe, expect, it, vi } from "vitest";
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
