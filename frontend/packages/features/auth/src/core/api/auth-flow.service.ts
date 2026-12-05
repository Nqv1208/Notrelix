import type { User } from "../types/auth";
import { isSafeReturnPath } from "../utils/safe-return-path";

/**
 * The calls behind the sign-in pages that go past the plain login: which way
 * an email signs in, the second step, the Google/GitHub round trip, the
 * guest invitation. The backend answers are read into the pages' models in
 * this one file; the pages never see a wire shape.
 */
export interface AuthFlowRequestOptions {
  skipAuthRefresh?: boolean;
  skipGlobalErrorToast?: boolean;
  headers?: Record<string, string>;
}

export interface AuthFlowApiClient {
  get<T>(url: string, options?: AuthFlowRequestOptions): Promise<T>;
  post<T>(
    url: string,
    body?: unknown,
    options?: AuthFlowRequestOptions,
  ): Promise<T>;
}

export const AUTH_FLOW_PATHS = {
  identify: "/auth/identify",
  login: "/auth/login",
  register: "/auth/register",
  mfaVerify: "/auth/mfa/verify",
  mfaRequiredEnrollmentStart: "/auth/mfa/required-enrollment/start",
  mfaRequiredEnrollmentComplete: "/auth/mfa/required-enrollment/complete",
  /** The browser is sent here (a redirect), never called with XHR. */
  oauthStart: (provider: string) =>
    `/auth/oauth/${encodeURIComponent(provider)}/start`,
  /** `POST`: answers the provider's authorization address, which the browser is then sent to. */
  ssoStart: "/auth/sso/start",
  /** `POST`: a native app trades the one-time code of a provider or company sign-in and its PKCE verifier for the session. */
  nativeExchange: "/auth/native/exchange",
  forgotPassword: "/auth/forgot-password",
  resetPassword: "/auth/reset-password",
  confirmEmail: "/auth/email-verification/confirm",
  resendEmailVerification: "/auth/email-verification/resend",
  invitationPreview: "/invitations/preview",
  invitationDecline: "/invitations/decline",
  invitationAcceptWithRegistration: "/invitations/accept-with-registration",
  invitationAccept: "/invitations/accept",
} as const;

/** `Identity.Auth.IdentifySignIn`: `SignInMethodDto`. */
interface IdentifyWire {
  readonly method?: string | null;
  readonly sso?: {
    readonly orgName?: string | null;
    readonly orgInitials?: string | null;
    readonly provider?: string | null;
    readonly providerLabel?: string | null;
    readonly enforced?: boolean | null;
  } | null;
}

/** How an email signs in: with a password, or through its company's provider. */
export interface IdentifyResult {
  readonly method: "password" | "sso";
  readonly sso: {
    readonly orgName: string;
    readonly orgInitials: string;
    readonly provider: string;
    /** "Microsoft Entra". */
    readonly providerLabel: string;
    /** The company requires single sign-on: only the account Owner can still use a password. */
    readonly enforced: boolean;
  } | null;
}

/**
 * What a signed-in answer carries. The tokens are httpOnly cookies the page
 * never reads, so the result is the user and when the session ends.
 */
export interface SessionResult {
  readonly user: User;
  readonly expiresAt: string | null;
}

/** A password that opens the account, or asks for the second step first. */
export type LoginResult =
  | ({ readonly kind: "session" } & SessionResult)
  | {
      readonly kind: "mfa";
      readonly challengeToken: string;
      /** How the second step is answered ("totp"); the page asks for the app's digits or a recovery code. */
      readonly method: string | null;
      readonly expiresAt: string | null;
    }
  | {
      /** The Account requires two-step verification and the person has none: no session, only this token (kept in memory). */
      readonly kind: "enroll";
      readonly enrollmentToken: string;
      readonly expiresAt: string | null;
    };

/** The authenticator the required enrolment adds: its key and setup address, shown once. */
export interface RequiredEnrollment {
  readonly methodId: string;
  readonly secret: string;
  readonly otpAuthUri: string;
}

/** `Identity.Auth.Login` / `Identity.Mfa.VerifyChallenge`: `AuthSessionResponse`. */
interface AuthSessionWire {
  readonly expiresAt?: string | null;
  readonly user?: {
    readonly id?: string;
    readonly email?: string | null;
    readonly name?: string | null;
    readonly avatarUrl?: string | null;
  } | null;
  readonly mfaRequired?: boolean;
  readonly mfaChallengeToken?: string | null;
  readonly mfaMethod?: string | null;
  readonly mfaExpiresAt?: string | null;
  readonly mfaEnrollmentRequired?: boolean;
  readonly mfaEnrollmentToken?: string | null;
  readonly recoveryCodes?: readonly string[] | null;
}

function toUser(wire: AuthSessionWire["user"]): User {
  return {
    id: wire?.id ?? "",
    email: wire?.email ?? "",
    name: wire?.name ?? "",
    avatarUrl: wire?.avatarUrl ?? null,
  };
}

/** The one place the session answer is read into the page's model. */
export function toLoginResult(wire: AuthSessionWire): LoginResult {
  if (wire.mfaRequired && wire.mfaChallengeToken)
    return {
      kind: "mfa",
      challengeToken: wire.mfaChallengeToken,
      method: wire.mfaMethod ?? null,
      expiresAt: wire.mfaExpiresAt ?? null,
    };
  if (wire.mfaEnrollmentRequired && wire.mfaEnrollmentToken)
    return {
      kind: "enroll",
      enrollmentToken: wire.mfaEnrollmentToken,
      expiresAt: wire.mfaExpiresAt ?? null,
    };
  return {
    kind: "session",
    user: toUser(wire.user),
    expiresAt: wire.expiresAt ?? null,
  };
}

export type InviteState = "valid" | "expired" | "used";

/** What the guest invitation says before anyone accepts it. */
export interface InvitePreview {
  readonly state: InviteState;
  readonly inviterName: string;
  readonly inviterInitials: string;
  readonly orgName: string;
  readonly boardTitle: string;
  readonly level: "viewer" | "commenter" | "editor";
  /** ISO day the access ends; null = it does not. */
  readonly expiresOn: string | null;
  /** The invited email; withheld when the invitation cannot be used. */
  readonly email: string | null;
  /** The invitation carries no name: the guest types their own. */
  readonly name: string | null;
  /** The email already has a Notrelix account. */
  readonly hasAccount: boolean;
  /** The role a workspace invitation offers; null for a guest invitation to one board. */
  readonly workspaceRole: "member" | "guest" | null;
}

export interface InviteAcceptResult {
  /** Where the guest lands: the board they were invited to, else the workspace. */
  readonly redirectTo: string;
  /** A second press of the link: no session was issued, the guest signs in. */
  readonly alreadyAccepted: boolean;
  /** The session the registration opened; null when none was. */
  readonly session: SessionResult | null;
}

/** `Workspaces.Invitations.GetInvitationByToken`: `InvitationPreviewDto`. */
interface InvitationPreviewWire {
  readonly state?: string | null;
  readonly inviterName?: string | null;
  readonly workspaceName?: string | null;
  readonly role?: string | null;
  readonly resourceKind?: string | null;
  readonly resourceTitle?: string | null;
  readonly resourceLevel?: string | null;
  readonly expiresOn?: string | null;
  readonly email?: string | null;
  readonly hasAccount?: boolean;
}

/** `AcceptInvitationWithRegistrationResponse`. */
interface AcceptWithRegistrationWire {
  readonly workspaceId?: string;
  readonly resourceKind?: string | null;
  readonly resourceId?: string | null;
  readonly alreadyAccepted?: boolean;
  readonly expiresAt?: string | null;
  readonly user?: AuthSessionWire["user"] & { emailConfirmed?: boolean };
}

/** `AcceptInvitationResultDto`. */
interface AcceptInvitationWire {
  readonly workspaceId?: string;
  readonly resourceKind?: string | null;
  readonly resourceId?: string | null;
}

const BOARD_KIND = "work-management.board";

function initialsOf(name: string): string {
  const letters = name
    .trim()
    .split(/\s+/)
    .filter(Boolean)
    .map((word) => Array.from(word)[0]?.toUpperCase() ?? "");
  return letters.length <= 2
    ? letters.join("")
    : `${letters[0]}${letters[letters.length - 1]}`;
}

function levelOf(wire: string | null | undefined): InvitePreview["level"] {
  const level = wire?.toLowerCase();
  return level === "editor" || level === "commenter" ? level : "viewer";
}

/** A workspace invitation names no resource and offers a role; a board invitation names its board. */
function workspaceRoleOf(
  wire: InvitationPreviewWire,
): InvitePreview["workspaceRole"] {
  if (wire.resourceKind) return null;
  const role = wire.role?.toLowerCase();
  return role === "member" || role === "guest" ? role : null;
}

/** The one place the invitation preview is read into the page's model. */
export function toInvitePreview(wire: InvitationPreviewWire): InvitePreview {
  const state =
    wire.state === "expired" || wire.state === "used" ? wire.state : "valid";
  const workspaceName = wire.workspaceName ?? "";
  const inviterName = wire.inviterName ?? "";
  return {
    state,
    inviterName,
    inviterInitials: initialsOf(inviterName),
    orgName: workspaceName,
    boardTitle: wire.resourceTitle ?? workspaceName,
    level: levelOf(wire.resourceLevel),
    expiresOn: wire.expiresOn ?? null,
    email: wire.email ?? null,
    name: null,
    hasAccount: wire.hasAccount ?? false,
    workspaceRole: workspaceRoleOf(wire),
  };
}

/** The board the guest was invited to, else the workspace the invitation is in. */
function landingOf(wire: {
  workspaceId?: string;
  resourceKind?: string | null;
  resourceId?: string | null;
}): string {
  const workspace = `/workspaces/${encodeURIComponent(wire.workspaceId ?? "")}`;
  return wire.resourceKind === BOARD_KIND && wire.resourceId
    ? `${workspace}/boards/${encodeURIComponent(wire.resourceId)}`
    : workspace;
}

const QUIET: AuthFlowRequestOptions = {
  skipAuthRefresh: true,
  skipGlobalErrorToast: true,
};

export function createAuthFlowService(api: AuthFlowApiClient) {
  return {
    async identify(email: string): Promise<IdentifyResult> {
      const wire = await api.post<IdentifyWire>(
        AUTH_FLOW_PATHS.identify,
        { email },
        QUIET,
      );
      const sso = wire.sso;
      return wire.method === "sso" && sso
        ? {
            method: "sso",
            sso: {
              orgName: sso.orgName ?? "",
              orgInitials: sso.orgInitials ?? "",
              provider: sso.provider ?? "",
              providerLabel: sso.providerLabel ?? "",
              enforced: sso.enforced === true,
            },
          }
        : { method: "password", sso: null };
    },
    /**
     * Registers a person. The answer is the same for a new address and for one
     * that already has an account (nothing in it says which) and opens no
     * session: the person confirms the email and signs in.
     */
    async register(data: { name: string; email: string; password: string }) {
      await api.post<void>(AUTH_FLOW_PATHS.register, data, QUIET);
    },
    async login(data: { email: string; password: string }) {
      return toLoginResult(
        await api.post<AuthSessionWire>(AUTH_FLOW_PATHS.login, data, QUIET),
      );
    },
    /**
     * Answers the second step with the code and the challenge the login gave.
     * After a provider sign-in the challenge is the backend's httpOnly cookie:
     * the page has none, sends the code alone and the API reads the cookie.
     */
    async verifyMfa(data: { challengeToken?: string | null; code: string }) {
      const { challengeToken, code } = data;
      return toLoginResult(
        await api.post<AuthSessionWire>(
          AUTH_FLOW_PATHS.mfaVerify,
          challengeToken ? { challengeToken, code } : { code },
          QUIET,
        ),
      );
    },
    /**
     * Starts the authenticator the Account requires. The token is the login's (in memory only);
     * after a provider sign-in it is the backend's httpOnly cookie, so `null` sends no body token.
     */
    async startRequiredEnrollment(
      enrollmentToken: string | null,
    ): Promise<RequiredEnrollment> {
      const wire = await api.post<{
        mfaMethodId?: string;
        secret?: string | null;
        otpAuthUri?: string | null;
      }>(
        AUTH_FLOW_PATHS.mfaRequiredEnrollmentStart,
        enrollmentToken ? { enrollmentToken } : {},
        QUIET,
      );
      return {
        methodId: wire.mfaMethodId ?? "",
        secret: wire.secret ?? "",
        otpAuthUri: wire.otpAuthUri ?? "",
      };
    },
    /** The first code opens the session; the recovery codes come back once. */
    async completeRequiredEnrollment(data: {
      enrollmentToken: string | null;
      methodId: string;
      code: string;
    }): Promise<SessionResult & { readonly recoveryCodes: readonly string[] }> {
      const { enrollmentToken, methodId, code } = data;
      const wire = await api.post<AuthSessionWire>(
        AUTH_FLOW_PATHS.mfaRequiredEnrollmentComplete,
        {
          ...(enrollmentToken ? { enrollmentToken } : {}),
          mfaMethodId: methodId,
          // Authenticator apps group the digits ("123 456"); the backend wants six.
          code: code.replace(/\s+/g, ""),
        },
        QUIET,
      );
      return {
        user: toUser(wire.user),
        expiresAt: wire.expiresAt ?? null,
        recoveryCodes: wire.recoveryCodes ?? [],
      };
    },
    /**
     * Where the browser goes to sign in with Google or GitHub (path under
     * the API base). The provider's page and the way back are the backend's:
     * it sets the session cookies and redirects to the web `/auth/callback`
     * (with `?returnTo=` when the path is safe), to `/sign-in?step=mfa` when a
     * second step is due, or to `/sign-in?error=<code>`.
     */
    oauthStartPath(provider: string, returnUrl?: string | null): string {
      const path = AUTH_FLOW_PATHS.oauthStart(provider);
      return isSafeReturnPath(returnUrl)
        ? `${path}?returnUrl=${encodeURIComponent(returnUrl)}`
        : path;
    },
    /**
     * Starts the company sign-in for an email whose domain routes to a provider. The answer is the
     * provider's address; the way back is the backend's callback, which sets the session cookies and
     * redirects like the Google one (`/auth/callback`, `/sign-in?step=mfa`, or `/sign-in?error=<code>`).
     * Not routable (unverified domain, no provider, provider off) answers 404 `identity.sso.unavailable`.
     */
    async startSso(
      email: string,
      returnUrl?: string | null,
    ): Promise<{ authorizationUrl: string }> {
      const wire = await api.post<{ authorizationUrl?: unknown }>(
        AUTH_FLOW_PATHS.ssoStart,
        isSafeReturnPath(returnUrl) ? { email, returnUrl } : { email },
        QUIET,
      );
      if (typeof wire?.authorizationUrl !== "string" || !wire.authorizationUrl)
        throw new Error("sso.start: no authorization address");
      return { authorizationUrl: wire.authorizationUrl };
    },
    /**
     * `Identity.Auth.OAuth.NativeStart` (provider) or `Identity.Auth.Sso.Start` (company, with the email): only the app
     * starts a native sign-in, by header. The answer is a Notrelix page that asks the person to confirm before the browser
     * goes to the provider, and the id of the flow; every redirect back to the app carries it as `flow=`.
     */
    async startNativeSignIn(value: {
      provider: "github" | "google" | "microsoft" | "sso";
      email?: string;
      codeChallenge: string;
      client: "desktop" | "mobile";
    }): Promise<{ authorizeUrl: string; flowId: string }> {
      const wire = await api.post<{
        authorizeUrl?: unknown;
        flowId?: unknown;
      }>(
        value.provider === "sso"
          ? AUTH_FLOW_PATHS.ssoStart
          : AUTH_FLOW_PATHS.oauthStart(value.provider),
        {
          ...(value.provider === "sso" ? { email: value.email } : {}),
          codeChallenge: value.codeChallenge,
          returnUri: "notrelix://auth/callback",
        },
        { ...QUIET, headers: { "X-Notrelix-Client": value.client } },
      );
      if (
        typeof wire?.authorizeUrl !== "string" ||
        !wire.authorizeUrl ||
        typeof wire.flowId !== "string"
      )
        throw new Error("native.start: no authorize address");
      return { authorizeUrl: wire.authorizeUrl, flowId: wire.flowId };
    },
    /**
     * `Identity.Auth.Native.Exchange`: what a native password sign-in answers (tokens in the body, or the
     * second step). A wrong verifier, a used or expired code or another client kind answers 401 and burns the code.
     */
    exchangeNativeCode(value: {
      code: string;
      codeVerifier: string;
      client: "desktop" | "mobile";
    }) {
      return api.post<Record<string, unknown>>(
        AUTH_FLOW_PATHS.nativeExchange,
        { code: value.code, codeVerifier: value.codeVerifier },
        { ...QUIET, headers: { "X-Notrelix-Client": value.client } },
      );
    },
    forgotPassword(email: string) {
      return api.post<void>(AUTH_FLOW_PATHS.forgotPassword, { email }, QUIET);
    },
    /**
     * `Identity.Auth.ResetPassword`: a wrong, used or expired code answers the same 400;
     * five wrong codes answer `identity.auth.too-many-attempts`.
     */
    resetPassword(value: { email: string; code: string; newPassword: string }) {
      return api.post<void>(AUTH_FLOW_PATHS.resetPassword, value, QUIET);
    },
    /** `Identity.Auth.ConfirmEmail`: a token that is used up or expired answers 400. */
    confirmEmail(token: string) {
      return api.post<void>(AUTH_FLOW_PATHS.confirmEmail, { token }, QUIET);
    },
    /** `Identity.Auth.ResendEmailVerification`: always answers 200, whether or not the email has an account. */
    resendEmailVerification(email: string) {
      return api.post<void>(
        AUTH_FLOW_PATHS.resendEmailVerification,
        { email },
        QUIET,
      );
    },
    /** A token the server does not know answers 404. */
    async getInvite(token: string) {
      return toInvitePreview(
        await api.post<InvitationPreviewWire>(
          AUTH_FLOW_PATHS.invitationPreview,
          { token },
          QUIET,
        ),
      );
    },
    /**
     * Accepts without an account: creates it and opens the session. An email
     * that already has one answers 409; the page asks the guest to sign in.
     */
    async acceptInviteWithRegistration(
      token: string,
      data: { name: string; password: string },
    ): Promise<InviteAcceptResult> {
      const wire = await api.post<AcceptWithRegistrationWire>(
        AUTH_FLOW_PATHS.invitationAcceptWithRegistration,
        { token, ...data },
        QUIET,
      );
      return {
        redirectTo: landingOf(wire),
        alreadyAccepted: wire.alreadyAccepted ?? false,
        session: wire.user
          ? { user: toUser(wire.user), expiresAt: wire.expiresAt ?? null }
          : null,
      };
    },
    /** Accepts with the signed-in session; without one the call answers 401. */
    async acceptInvite(token: string): Promise<InviteAcceptResult> {
      const wire = await api.post<AcceptInvitationWire>(
        AUTH_FLOW_PATHS.invitationAccept,
        { token },
        QUIET,
      );
      return {
        redirectTo: landingOf(wire),
        alreadyAccepted: false,
        session: null,
      };
    },
    declineInvite(token: string) {
      return api.post<void>(
        AUTH_FLOW_PATHS.invitationDecline,
        { token },
        QUIET,
      );
    },
  };
}

export type AuthFlowService = ReturnType<typeof createAuthFlowService>;
