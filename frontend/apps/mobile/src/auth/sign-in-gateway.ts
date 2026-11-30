import {
  AUTH_FLOW_PATHS,
  IDENTITY_ERROR,
  EMAIL_NOT_CONFIRMED_ERROR,
  createAuthFlowService,
  isThrottled,
  readFlowError,
  toLoginResult,
} from "@notrelix/features-auth/core";
import { toSessionTokens, type MobileRuntime } from "@notrelix/runtime-mobile";
import { fetchWorkspaces } from "./workspaces-api";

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
  | "server";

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
  /** "Đăng nhập bằng tài khoản khác": ends the session opened by this sign-in. */
  signOut(): Promise<void>;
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
  if (flow.status === 401) return "invalid_credentials";
  return "server";
}

/** The gateway over the real API and the session store. */
export function createSignInGateway(runtime: MobileRuntime): SignInGateway {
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
        const result = toLoginResult(wire);
        if (result.kind === "enroll") throw new SignInError("enroll_required");
        if (result.kind === "mfa") {
          challengeToken = result.challengeToken;
          return { requiresCode: true, workspaces: [] };
        }
        return { requiresCode: false, workspaces: await open(wire) };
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
