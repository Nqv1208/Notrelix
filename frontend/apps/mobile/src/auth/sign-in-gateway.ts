import {
  AUTH_FLOW_PATHS,
  IDENTITY_ERROR,
  EMAIL_NOT_CONFIRMED_ERROR,
  PROVIDER_ERROR_KIND,
  createAuthFlowService,
  isThrottled,
  readFlowError,
  toLoginResult,
} from "@notrelix/features-auth/core";
import { PROVIDER_ERROR_COPY } from "@notrelix/features-auth/copy";
import { toSessionTokens, type MobileRuntime } from "@notrelix/runtime-mobile";
import {
  NATIVE_RETURN_URI,
  createFlowTracker,
  createPkce,
  type NativeFlowTracker,
  type PkceCrypto,
} from "./native-sign-in";
import { fetchWorkspaces } from "./workspaces-api";

export type SignInProvider = "github" | "google" | "microsoft" | "sso";

/** The key of the web catalog's sentence (`email.<key>`) for each way a provider sign-in ends. */
export type ProviderCopyKey =
  | (typeof PROVIDER_ERROR_COPY)[keyof typeof PROVIDER_ERROR_COPY]
  | "mfaRequired";
/** A provider or company sign-in that ended: the screen shows the web catalog's sentence for the key. */
export type ProviderFailure = `provider:${ProviderCopyKey}`;

export interface Workspace {
  readonly id: string;
  readonly name: string;
  readonly memberCount: number | null;
}

export type SignInFailure =
  | "invalid_email"
  | "invalid_credentials"
  | "invalid_code"
  /** Too many attempts: the account is locked for a while. */
  | "locked"
  /** The sign-in was refused until the email is confirmed. */
  | "email_unconfirmed"
  /** The company signs in through its provider, not a password. */
  | "sso_required"
  /** The Account requires two-step verification the person has not set up (done on the web). */
  | "enroll_required"
  /** The second step's challenge ran out: the password goes first again. */
  | "challenge_expired"
  /** The phone has no connection. */
  | "network"
  | "server"
  | ProviderFailure;

export class SignInError extends Error {
  constructor(readonly failure: SignInFailure) {
    super(failure);
    this.name = "SignInError";
  }
}

/** What the sign-in flow needs from the backend and the session. */
export interface SignInGateway {
  /** Looks the email up; rejects `sso_required` when only the company provider can sign it in. */
  identify(email: string): Promise<void>;
  /** Password step: a session (workspaces listed) or a second step first. */
  signIn(
    email: string,
    password: string,
  ): Promise<{
    readonly requiresCode: boolean;
    readonly workspaces: readonly Workspace[];
  }>;
  verifyCode(input: {
    readonly code: string;
    readonly recovery: boolean;
  }): Promise<{ readonly workspaces: readonly Workspace[] }>;
  /** Sends the reset link. The answer never says whether the email exists. */
  forgotPassword(email: string): Promise<void>;
  /**
   * Provider or company sign-in through the browser. Resolves like `signIn`, or null when the person closed the
   * browser without finishing; rejects with the failure to show. `email` is the company address (`sso` only).
   */
  signInWithProvider(
    provider: SignInProvider,
    email: string,
  ): Promise<{
    readonly requiresCode: boolean;
    readonly workspaces: readonly Workspace[];
  } | null>;
  /** "Đăng nhập bằng tài khoản khác": ends the session opened by this sign-in. */
  signOut(): Promise<void>;
}

/** The failure for a code a provider or company sign-in ended with; any other code reads as a plain failure. */
export function providerFailureOf(code: string | null): ProviderFailure {
  // The native codes are not on the web's `?error=` table: the person stopped, or the one-time code ran out.
  const kind =
    code === IDENTITY_ERROR.nativeCancelled
      ? "provider-denied"
      : code === IDENTITY_ERROR.nativeCodeInvalid
        ? "provider-expired"
        : (PROVIDER_ERROR_KIND as Record<string, string>)[code ?? ""];
  if (kind === "mfa-required") return "provider:mfaRequired";
  const key = (PROVIDER_ERROR_COPY as Record<string, ProviderCopyKey>)[
    kind ?? "provider-failed"
  ];
  return `provider:${key ?? "providerFailed"}`;
}

/** Reads a refused call into the failure the screen shows. */
export function failureOf(error: unknown): SignInFailure {
  if (error instanceof SignInError) return error.failure;
  const flow = readFlowError(error);
  if (flow.network) return "network";
  if (isThrottled(flow) || flow.code === IDENTITY_ERROR.tooManyAttempts)
    return "locked";
  switch (flow.code) {
    case IDENTITY_ERROR.invalidCredentials:
      return "invalid_credentials";
    case IDENTITY_ERROR.invalidCode:
      return "invalid_code";
    case IDENTITY_ERROR.challengeInvalid:
      return "challenge_expired";
    case IDENTITY_ERROR.authSsoRequired:
      return "sso_required";
    case EMAIL_NOT_CONFIRMED_ERROR:
      return "email_unconfirmed";
  }
  // A provider, company or native-exchange refusal says what happened in its own code.
  if (/^identity\.(oauth|sso|native)\./.test(flow.code ?? ""))
    return providerFailureOf(flow.code);
  if (flow.status === 401) return "invalid_credentials";
  return "server";
}

/** What the provider sign-in needs from the phone: random bytes and SHA-256, and the in-app browser. */
export interface NativeSignInPlatform {
  readonly crypto: PkceCrypto;
  /** Opens the authorize page; resolves with the link the browser came back with, or null when it was closed. */
  openAuthSession(url: string, returnUri: string): Promise<string | null>;
  /** Closes that browser (the flow ran out of time). */
  dismissAuthSession(): void;
}

/** The gateway over the real API and the session store. */
export function createSignInGateway(
  runtime: MobileRuntime,
  platform?: NativeSignInPlatform,
  tracker: NativeFlowTracker = createFlowTracker(),
): SignInGateway {
  const { api } = runtime.client;
  const flows = createAuthFlowService(api);
  /** The second step's challenge, kept in memory only between the password and the code. */
  let challengeToken: string | null = null;

  const open = async (wire: object) => {
    const tokens = toSessionTokens(wire);
    if (!tokens) throw new SignInError("server");
    await runtime.session.start(tokens);
    return fetchWorkspaces(runtime.client);
  };

  /** A password login and a native exchange answer alike: tokens, or the second step. */
  const finish = async (wire: object) => {
    const result = toLoginResult(wire);
    if (result.kind === "enroll") throw new SignInError("enroll_required");
    if (result.kind === "mfa") {
      challengeToken = result.challengeToken;
      return { requiresCode: true, workspaces: [] };
    }
    return { requiresCode: false, workspaces: await open(wire) };
  };

  const run = async <T>(call: () => Promise<T>): Promise<T> => {
    try {
      return await call();
    } catch (error) {
      throw new SignInError(failureOf(error));
    }
  };

  return {
    identify: (email) =>
      run(async () => {
        const method = await flows.identify(email);
        if (method.method === "sso") throw new SignInError("sso_required");
      }),

    signIn: (email, password) =>
      run(async () => {
        const wire = await api.post<object>(
          AUTH_FLOW_PATHS.login,
          { email, password },
          { skipAuthRefresh: true, skipGlobalErrorToast: true },
        );
        return finish(wire);
      }),

    signInWithProvider: (provider, email) =>
      run(async () => {
        if (!platform) throw new SignInError("server");
        const { verifier, challenge } = await createPkce(platform.crypto);
        const start = await flows.startNativeSignIn({
          provider,
          ...(provider === "sso" ? { email } : {}),
          codeChallenge: challenge,
          client: "mobile",
        });
        const { expired } = tracker.begin(start.flowId, verifier);
        const outcome = await Promise.race([
          platform.openAuthSession(start.authorizeUrl, NATIVE_RETURN_URI),
          expired.then(() => "expired" as const),
        ]);
        if (outcome === "expired") {
          platform.dismissAuthSession();
          throw new SignInError(
            providerFailureOf(IDENTITY_ERROR.oauthStateInvalid),
          );
        }
        if (outcome === null) {
          tracker.clear();
          return null;
        }
        const callback = tracker.accept(outcome);
        // The browser came back with a link that is not this flow's: nothing to trade.
        if (!callback) {
          tracker.clear();
          throw new SignInError(providerFailureOf(null));
        }
        if (callback.kind === "error")
          throw new SignInError(providerFailureOf(callback.error));
        const wire = await flows.exchangeNativeCode({
          code: callback.code,
          codeVerifier: callback.verifier,
          client: "mobile",
        });
        return finish(wire);
      }),

    verifyCode: ({ code }) =>
      run(async () => {
        if (!challengeToken) throw new SignInError("challenge_expired");
        const wire = await api.post<object>(
          AUTH_FLOW_PATHS.mfaVerify,
          { challengeToken, code },
          { skipAuthRefresh: true, skipGlobalErrorToast: true },
        );
        const workspaces = await open(wire);
        challengeToken = null;
        return { workspaces };
      }),

    forgotPassword: (email) => run(() => flows.forgotPassword(email)),

    signOut: async () => {
      challengeToken = null;
      await runtime.session.signOut();
    },
  };
}
