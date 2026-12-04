import { describe, expect, it } from "vitest";
import { createNotrelixClient } from "@notrelix/contracts";
import { MockStore } from "../state/mock-store";
import { createMockFetch } from "../transport/create-mock-fetch";

/** The pre-login calls on the backend's own routes and shapes. */
function world() {
  const store = new MockStore();
  const fetchImpl = createMockFetch(store);
  const call = async (
    method: string,
    path: string,
    body?: unknown,
    headers: Record<string, string> = {},
  ) => {
    const response = await fetchImpl(`http://localhost:8000/api/v1${path}`, {
      method,
      headers: { "Content-Type": "application/json", ...headers },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
    const text = await response.text();
    return {
      status: response.status,
      body: text ? (JSON.parse(text) as Record<string, any>) : null,
    };
  };
  return { store, call };
}

describe("identify", () => {
  it("answers the method and the sso block, and 400 on a bad email", async () => {
    const { call } = world();
    expect(
      (await call("POST", "/auth/identify", { email: "ai@example.com" })).body,
    ).toEqual({ method: "password", sso: null });
    const company = await call("POST", "/auth/identify", {
      email: "ha@minhan.vn",
    });
    expect(company.body?.method).toBe("sso");
    expect(company.body?.sso).toEqual({
      orgName: "Minh An Group",
      orgInitials: "MA",
      provider: "oidc",
      providerLabel: "OpenID Connect",
      enforced: false,
    });
    const bad = await call("POST", "/auth/identify", { email: "x" });
    expect(bad.status).toBe(400);
    expect(bad.body?.errorCode).toBe("validation.failed");
    expect(bad.body?.errors?.Email).toBeTruthy();
  });
});

describe("resend the confirmation link", () => {
  it("answers 200 for a known and an unknown address alike, and 400 on a bad email", async () => {
    const { call } = world();
    const known = await call("POST", "/auth/email-verification/resend", {
      email: "ai@example.com",
    });
    const unknown = await call("POST", "/auth/email-verification/resend", {
      email: "khong-co@example.org",
    });
    expect(known.status).toBe(200);
    expect(unknown).toEqual(known);
    const bad = await call("POST", "/auth/email-verification/resend", {
      email: "x",
    });
    expect(bad.status).toBe(400);
    expect(bad.body?.errorCode).toBe("validation.failed");
  });
});

describe("provider sign-in", () => {
  it("opens the session on the backend's start route", async () => {
    const { call, store } = world();
    store.logoutCurrentUser();
    expect((await call("GET", "/auth/me")).status).toBe(401);
    expect((await call("GET", "/auth/oauth/google/start")).status).toBe(200);
    expect((await call("GET", "/auth/me")).status).toBe(200);
  });

  it("says where the backend's redirect lands, with a safe return path only", async () => {
    const { call } = world();
    const safe = await call(
      "GET",
      "/auth/oauth/google/start?returnUrl=%2Fworkspaces%2Fw1%2Fboards%2Fb1",
    );
    expect(safe.body?.redirectTo).toBe(
      "/auth/callback?returnTo=%2Fworkspaces%2Fw1%2Fboards%2Fb1",
    );
    for (const unsafe of [
      "//evil.com",
      "%2F%5Cevil.com",
      "https%3A%2F%2Fevil.com",
      "%2F%252F%252Fevil.com",
    ]) {
      const refused = await call(
        "GET",
        `/auth/oauth/google/start?returnUrl=${unsafe}`,
      );
      expect(refused.body?.redirectTo).toBe("/auth/callback");
    }
  });

  it("hands the second step to a cookie, not to the URL, for the provider whose account has an authenticator", async () => {
    const { call, store } = world();
    store.logoutCurrentUser();
    const start = await call("GET", "/auth/oauth/github/start");
    expect(start.body?.redirectTo).toBe("/sign-in?step=mfa");
    expect(JSON.stringify(start.body)).not.toContain("challenge");
    // No session yet.
    expect((await call("GET", "/auth/me")).status).toBe(401);
    // The code alone opens it: the challenge is the cookie.
    const wrong = await call("POST", "/auth/mfa/verify", { code: "000000" });
    expect(wrong.body?.errorCode).toBe("identity.mfa.invalid-code");
    const ok = await call("POST", "/auth/mfa/verify", { code: "482931" });
    expect(ok.status).toBe(200);
    expect((await call("GET", "/auth/me")).status).toBe(200);
    // The cookie is cleared with the challenge: a second try has nothing to verify.
    const again = await call("POST", "/auth/mfa/verify", { code: "482931" });
    expect(again.body?.errorCode).toBe("identity.mfa.challenge-invalid");
  });

  it("keeps the return path through the second step and clears the cookie when the challenge is out of tries", async () => {
    const { call } = world();
    const start = await call(
      "GET",
      "/auth/oauth/github/start?returnUrl=%2Fhome",
    );
    expect(start.body?.redirectTo).toBe("/sign-in?step=mfa&returnTo=%2Fhome");
    for (let attempt = 1; attempt <= 4; attempt += 1)
      expect(
        (await call("POST", "/auth/mfa/verify", { code: "000000" })).body
          ?.errorCode,
      ).toBe("identity.mfa.invalid-code");
    expect(
      (await call("POST", "/auth/mfa/verify", { code: "000000" })).body
        ?.errorCode,
    ).toBe("identity.mfa.challenge-invalid");
    expect(
      (await call("POST", "/auth/mfa/verify", { code: "482931" })).body
        ?.errorCode,
    ).toBe("identity.mfa.challenge-invalid");
  });

  it("with no cookie and no challenge the second step answers an expired verification", async () => {
    const { call } = world();
    expect(
      (await call("POST", "/auth/mfa/verify", { code: "482931" })).body
        ?.errorCode,
    ).toBe("identity.mfa.challenge-invalid");
  });
});

describe("invitations", () => {
  it("previews with the backend's shape and never leaks a used invitation's guest", async () => {
    const { call } = world();
    const valid = await call("POST", "/invitations/preview", {
      token: "invite-erp-guest",
    });
    expect(valid.body).toMatchObject({
      state: "valid",
      workspaceName: "Minh An Group",
      resourceKind: "work-management.board",
      resourceTitle: "Triển khai ERP Q4",
      resourceLevel: "Viewer",
      expiresOn: "2027-01-31",
      email: "tuan@doitac-erp.vn",
      hasAccount: false,
    });
    const used = await call("POST", "/invitations/preview", {
      token: "invite-erp-used",
    });
    expect(used.body).toMatchObject({
      state: "used",
      email: null,
      hasAccount: false,
    });
    expect(
      (await call("POST", "/invitations/preview", { token: "nope" })).status,
    ).toBe(404);
  });

  it("accepts with registration once; a second press adds nobody and opens no session", async () => {
    const { call, store } = world();
    store.logoutCurrentUser();
    const short = await call("POST", "/invitations/accept-with-registration", {
      token: "invite-erp-guest",
      name: "Tuấn",
      password: "ngan",
    });
    expect(short.status).toBe(400);
    expect(short.body?.errors?.Password).toBeTruthy();
    const first = await call("POST", "/invitations/accept-with-registration", {
      token: "invite-erp-guest",
      name: "Tuấn",
      password: "mot-mat-khau",
    });
    expect(first.status).toBe(200);
    expect(first.body).toMatchObject({
      workspaceId: "mock-workspace-primary",
      resourceKind: "work-management.board",
      resourceId: "mock-board-erp",
      alreadyAccepted: false,
      user: { email: "tuan@doitac-erp.vn", name: "Tuấn" },
    });
    expect((await call("GET", "/auth/me")).status).toBe(200);
    store.logoutCurrentUser();
    const second = await call("POST", "/invitations/accept-with-registration", {
      token: "invite-erp-guest",
      name: "Tuấn",
      password: "mot-mat-khau",
    });
    expect(second.body).toMatchObject({ alreadyAccepted: true, user: null });
    expect((await call("GET", "/auth/me")).status).toBe(401);
  });

  it("answers 409 for an email that has an account and 400 for an expired link", async () => {
    const { call } = world();
    expect(
      (
        await call("POST", "/invitations/accept-with-registration", {
          token: "invite-erp-existing",
          name: "Hà",
          password: "mot-mat-khau",
        })
      ).status,
    ).toBe(409);
    expect(
      (
        await call("POST", "/invitations/accept-with-registration", {
          token: "invite-erp-expired",
          name: "Khách",
          password: "mot-mat-khau",
        })
      ).status,
    ).toBe(400);
  });

  it("the signed-in accept needs the session", async () => {
    const { call, store } = world();
    store.logoutCurrentUser();
    expect(
      (
        await call("POST", "/invitations/accept", {
          token: "invite-erp-existing",
        })
      ).status,
    ).toBe(401);
    store.loginCurrentUser();
    const accepted = await call("POST", "/invitations/accept", {
      token: "invite-erp-existing",
    });
    expect(accepted.status).toBe(200);
    expect(accepted.body?.resourceId).toBe("mock-board-erp");
  });

  it("declines with 204, twice, and refuses an expired or accepted one", async () => {
    const { call } = world();
    const decline = (token: string) =>
      call("POST", "/invitations/decline", { token });
    expect((await decline("invite-erp-guest")).status).toBe(204);
    expect((await decline("invite-erp-guest")).status).toBe(204);
    expect((await decline("invite-erp-expired")).status).toBe(400);
    expect((await decline("nope")).status).toBe(404);
  });
});

describe("CSRF on the anonymous calls", () => {
  it("bootstraps the pair once and sends it on every unsafe call of the flow", async () => {
    const store = new MockStore();
    const inner = createMockFetch(store);
    const seen: Array<{ method: string; path: string; csrf: string | null }> =
      [];
    const fetchImpl: typeof fetch = (input, init) => {
      const headers = new Headers(init?.headers);
      seen.push({
        method: (init?.method ?? "GET").toUpperCase(),
        path: new URL(String(input)).pathname,
        csrf: headers.get("X-CSRF-Token"),
      });
      return inner(input, init);
    };
    const client = createNotrelixClient({
      baseUrl: "http://localhost:8000/api/v1",
      fetchImpl,
    });
    await client.api.post("/auth/identify", { email: "ai@example.com" });
    await client.api.post("/invitations/preview", {
      token: "invite-erp-guest",
    });
    await client.api.post("/invitations/decline", {
      token: "invite-erp-guest",
    });
    const bootstraps = seen.filter((call) => call.path.endsWith("/auth/csrf"));
    expect(bootstraps).toHaveLength(1);
    const unsafe = seen.filter((call) => call.method === "POST");
    expect(unsafe).toHaveLength(3);
    for (const call of unsafe) expect(call.csrf).toBe("mock-csrf-token");
  });
});

describe("required two-step enrolment and the Account policy", () => {
  const password = "mock-pass-phrase-2026";

  it("signs the enrolment person in only while the Account requires it, and finishes with the first code", async () => {
    const { call } = world();
    const email = "required-mfa@mock.test";
    // Off: an ordinary session.
    expect(
      (await call("POST", "/auth/login", { email, password })).body?.user,
    ).toBeTruthy();
    expect(
      (await call("PUT", "/accounts/security-policy/mfa", { required: true }))
        .status,
    ).toBe(204);
    expect((await call("GET", "/accounts/security-policy")).body).toEqual({
      requireMfa: true,
      canManage: true,
    });

    const login = await call("POST", "/auth/login", { email, password });
    expect(login.body?.mfaEnrollmentRequired).toBe(true);
    expect(login.body?.user).toBeUndefined();
    const token = login.body?.mfaEnrollmentToken as string;

    const start = await call("POST", "/auth/mfa/required-enrollment/start", {
      enrollmentToken: token,
    });
    expect(start.body?.secret).toBeTruthy();
    const wrong = await call("POST", "/auth/mfa/required-enrollment/complete", {
      enrollmentToken: token,
      mfaMethodId: start.body?.mfaMethodId,
      code: "000000",
    });
    expect(wrong.body?.errorCode).toBe("identity.mfa.invalid-code");
    const done = await call("POST", "/auth/mfa/required-enrollment/complete", {
      enrollmentToken: token,
      mfaMethodId: start.body?.mfaMethodId,
      code: "482931",
    });
    expect(done.body?.recoveryCodes).toHaveLength(8);
    // The token is single use.
    expect(
      (
        await call("POST", "/auth/mfa/required-enrollment/start", {
          enrollmentToken: token,
        })
      ).body?.errorCode,
    ).toBe("identity.mfa.challenge-invalid");
  });

  it("refuses a refresh without a factor and the turning off of the factor while the Account requires it", async () => {
    const { call, store } = world();
    const security = store.accountPages.securityOf(
      store.getCurrentUser().id,
      (minutes) => store.getClock().offsetMinutes(minutes),
    );
    store.auth.accountMfaRequired = true;
    // With a factor: turning it off is refused and the factor stays.
    security.twoFactorEnabled = true;
    const disable = await call("POST", "/auth/mfa/disable", {
      stepUpToken: "any",
    });
    expect(disable.status).toBe(409);
    expect(disable.body?.errorCode).toBe("identity.mfa.required-by-account");
    expect(security.twoFactorEnabled).toBe(true);
    // Without one: no new token.
    security.twoFactorEnabled = false;
    const refresh = await call("POST", "/auth/refresh");
    expect(refresh.status).toBe(401);
    expect(refresh.body?.errorCode).toBe(
      "identity.auth.mfa-enrollment-required",
    );
  });

  it("answers 403 to the policy write of a person who is not the Owner and shows the fact in workspace settings", async () => {
    const { call, store } = world();
    store.auth.accountOwner = false;
    expect(
      (await call("GET", "/accounts/security-policy")).body?.canManage,
    ).toBe(false);
    expect(
      (await call("PUT", "/accounts/security-policy/mfa", { required: true }))
        .status,
    ).toBe(403);
    store.auth.accountOwner = true;
    expect(
      (await call("GET", "/accounts/security-policy")).body?.canManage,
    ).toBe(true);
    await call("PUT", "/accounts/security-policy/mfa", { required: true });
    const workspace = store.getWorkspaces()[0]!;
    const settings = await call("GET", `/workspaces/${workspace.id}/settings`);
    expect(settings.body?.enforceMfa).toBe(true);
  });
});

describe("Microsoft sign-in", () => {
  it("never creates an account: an identity that is not linked is refused with its own code", async () => {
    const { call, store } = world();
    store.logoutCurrentUser();
    const start = await call("GET", "/auth/oauth/microsoft/start");
    expect(start.body?.redirectTo).toBe(
      "/sign-in?error=identity.oauth.not-linked",
    );
    expect((await call("GET", "/auth/me")).status).toBe(401);
  });

  it("signs in the identity that was linked from Account settings", async () => {
    const { call, store } = world();
    const user = store.getCurrentUser();
    store.accountPages
      .securityOf(user.id, (minutes) => store.getClock().offsetMinutes(minutes))
      .linkedProviders.push("Microsoft");
    store.logoutCurrentUser();
    const start = await call("GET", "/auth/oauth/microsoft/start");
    expect(start.body?.redirectTo).toBe("/auth/callback");
    expect((await call("GET", "/auth/me")).status).toBe(200);
  });

  it("does not offer Apple any more", async () => {
    const { call } = world();
    const start = await call("GET", "/auth/oauth/apple/start");
    expect(start.body?.redirectTo).toBe(
      "/sign-in?error=identity.oauth.provider-unavailable",
    );
  });
});

describe("native sign-in", () => {
  const VERIFIER = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk-abc";
  const RETURN_URI = "notrelix://auth/callback";

  async function challengeOf(verifier: string): Promise<string> {
    const digest = await crypto.subtle.digest(
      "SHA-256",
      new TextEncoder().encode(verifier),
    );
    return btoa(String.fromCharCode(...new Uint8Array(digest)))
      .replaceAll("+", "-")
      .replaceAll("/", "_")
      .replace(/=+$/, "");
  }

  const NATIVE = { "X-Notrelix-Client": "desktop" };

  /** The app's start answers the confirmation page; the host plays the person's Tiếp tục by starting the provider with that flow. */
  async function nativeWorld(provider = "google", kind = "desktop") {
    const w = world();
    w.store.logoutCurrentUser();
    const challenge = await challengeOf(VERIFIER);
    const flow = await w.call(
      "POST",
      "/auth/native/start",
      { provider, codeChallenge: challenge, returnUri: RETURN_URI },
      { "X-Notrelix-Client": kind },
    );
    const flowId = String(flow.body?.authorizeUrl).split("/").pop();
    const start = await w.call(
      "GET",
      `/auth/oauth/${provider}/start?nativeFlow=${flowId}`,
    );
    return { ...w, flow, flowId, start, challenge };
  }

  const codeOf = (redirectTo: string) =>
    decodeURIComponent(redirectTo.split("?code=")[1] ?? "");

  const exchange = (
    call: ReturnType<typeof world>["call"],
    code: string,
    verifier = VERIFIER,
    kind = "desktop",
  ) =>
    call(
      "POST",
      "/auth/native/exchange",
      { code, codeVerifier: verifier },
      {
        "X-Notrelix-Client": kind,
      },
    );

  it("hands the app a one-time code and opens no session before the exchange", async () => {
    const { start, call } = await nativeWorld();
    expect(start.body?.redirectTo).toMatch(
      /^notrelix:\/\/auth\/callback\?code=/,
    );
    expect((await call("GET", "/auth/me")).status).toBe(401);
  });

  it("trades the code and the verifier for the tokens, once", async () => {
    const { start, call } = await nativeWorld();
    const code = codeOf(start.body?.redirectTo);
    const first = await exchange(call, code);
    expect(first.status).toBe(200);
    expect(first.body?.accessToken).toBeTruthy();
    expect(first.body?.refreshToken).toBeTruthy();
    const again = await exchange(call, code);
    expect(again.status).toBe(401);
    expect(again.body?.errorCode).toBe("identity.native.code-invalid");
  });

  it("refuses a wrong verifier and burns the code", async () => {
    const { start, call } = await nativeWorld();
    const code = codeOf(start.body?.redirectTo);
    const wrong = await exchange(call, code, "x".repeat(43));
    expect(wrong.status).toBe(401);
    expect(wrong.body?.errorCode).toBe("identity.native.verifier-invalid");
    expect((await exchange(call, code)).body?.errorCode).toBe(
      "identity.native.code-invalid",
    );
  });

  it("refuses another client kind and burns the code", async () => {
    const { start, call } = await nativeWorld();
    const code = codeOf(start.body?.redirectTo);
    const wrong = await exchange(call, code, VERIFIER, "mobile");
    expect(wrong.status).toBe(401);
    expect(wrong.body?.errorCode).toBe("identity.native.client-mismatch");
    expect((await exchange(call, code)).status).toBe(401);
  });

  it("answers the second step in the body for the account that has an authenticator", async () => {
    const { start, call } = await nativeWorld("github");
    const answer = await exchange(call, codeOf(start.body?.redirectTo));
    expect(answer.status).toBe(200);
    expect(answer.body?.mfaRequired).toBe(true);
    expect(answer.body?.mfaChallengeToken).toBeTruthy();
  });

  it("redirects a refusal to the app with the error code", async () => {
    const { start } = await nativeWorld("microsoft");
    expect(start.body?.redirectTo).toBe(
      `${RETURN_URI}?error=identity.oauth.not-linked`,
    );
  });

  it("carries a company sign-in through the system browser to the same one-time code", async () => {
    const { call, store } = world();
    store.logoutCurrentUser();
    const flow = await call(
      "POST",
      "/auth/native/start",
      {
        provider: "sso",
        email: "ha@minhan.vn",
        codeChallenge: await challengeOf(VERIFIER),
        returnUri: RETURN_URI,
      },
      NATIVE,
    );
    expect(flow.status).toBe(200);
    const flowId = String(flow.body?.authorizeUrl).split("/").pop();
    const start = await call("POST", "/auth/sso/start", {
      email: "ha@minhan.vn",
      nativeFlow: flowId,
    });
    expect(start.status).toBe(200);
    const state = new URL(start.body?.authorizationUrl).searchParams.get(
      "state",
    );
    const callback = await call(
      "GET",
      `/auth/sso/callback?code=mock-code&state=${state}`,
    );
    expect(callback.body?.redirectTo).toMatch(
      /^notrelix:\/\/auth\/callback\?code=/,
    );
    expect((await call("GET", "/auth/me")).status).toBe(401);
    const done = await exchange(call, codeOf(callback.body?.redirectTo));
    expect(done.status).toBe(200);
    expect(done.body?.accessToken).toBeTruthy();
  });

  it("answers the confirmation page, not a provider address, and contacts no provider before the person confirms", async () => {
    const { flow, call } = await nativeWorld();
    expect(flow.status).toBe(200);
    expect(flow.body?.authorizeUrl).toMatch(
      /\/auth\/native\/flow\/native-flow-/,
    );
    expect(JSON.stringify(flow.body)).not.toContain("codeChallenge");
    expect((await call("GET", "/auth/me")).status).toBe(401);
  });

  it("ends the flow when the person chooses Huỷ, and a flow is used once", async () => {
    const w = world();
    const challenge = await challengeOf(VERIFIER);
    const flow = await w.call(
      "POST",
      "/auth/native/start",
      { provider: "github", codeChallenge: challenge, returnUri: RETURN_URI },
      NATIVE,
    );
    const flowId = String(flow.body?.authorizeUrl).split("/").pop();
    const cancelled = await w.call(
      "GET",
      `/auth/oauth/github/start?nativeFlow=${flowId}&cancel=1`,
    );
    expect(cancelled.body?.redirectTo).toBe(
      `${RETURN_URI}?error=identity.native.cancelled`,
    );
    const reused = await w.call(
      "GET",
      `/auth/oauth/github/start?nativeFlow=${flowId}`,
    );
    expect(reused.status).toBe(400);
    expect(reused.body?.errorCode).toBe("identity.native.invalid-request");
  });

  it("keeps a plain link with client in the query a web flow", async () => {
    const { call, store } = world();
    store.logoutCurrentUser();
    const challenge = await challengeOf(VERIFIER);
    const start = await call(
      "GET",
      `/auth/oauth/google/start?client=desktop&codeChallenge=${challenge}&returnUri=${encodeURIComponent(RETURN_URI)}`,
    );
    expect(start.body?.redirectTo).toBe("/auth/callback");
    expect((await call("GET", "/auth/me")).status).toBe(200);
  });

  it("refuses a native start with a return address off the allowlist, or without the header, with 400", async () => {
    const { call } = world();
    const challenge = await challengeOf(VERIFIER);
    for (const returnUri of ["https://evil.example/cb", `${RETURN_URI}/`, ""]) {
      const refused = await call(
        "POST",
        "/auth/native/start",
        { provider: "github", codeChallenge: challenge, returnUri },
        NATIVE,
      );
      expect(refused.status).toBe(400);
      expect(refused.body?.errorCode).toBe("identity.native.invalid-request");
    }
    const noHeader = await call("POST", "/auth/native/start", {
      provider: "github",
      codeChallenge: challenge,
      returnUri: RETURN_URI,
    });
    expect(noHeader.status).toBe(400);
  });
});
