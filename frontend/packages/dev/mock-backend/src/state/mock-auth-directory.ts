import { wallClockMs } from "./clock";
import { MOCK_SSO, MockSsoState, type MockSsoRoute } from "./mock-sso";

/**
 * Who can sign in, and how, in the mock world: the accounts with a password and a second step, the company domains that
 * sign in through their own identity provider, the sign-in attempts and the
 * lock, the guest invitations. Test values for the mock only; no real
 * account is behind any of them.
 */
/** What a native app asked for before the person confirmed it. */
export interface MockNativeFlow {
  kind: "desktop" | "mobile";
  challenge: string;
  provider: string;
  email: string | null;
}

/** What a native one-time code stands for. */
export interface MockNativeGrant {
  kind: "desktop" | "mobile";
  challenge: string;
  /** Which provider opened it, and what the sign-in ended in. */
  provider: string | null;
  outcome: "session" | "mfa" | "enroll";
}

export const MOCK_AUTH = {
  /** A personal account with a password and an authenticator app. */
  personalEmail: "thuha.nguyen@gmail.com",
  personalName: "Nguyễn Thu Hà",
  personalPassword: "mock-pass-phrase-2026",
  /** The six digits the authenticator app shows for that account. */
  otpCode: "482931",
  /** One of the recovery codes handed out when the second step was set up. */
  backupCode: "BK7Q-M2XN-91TD",
  /** A person of an Account that requires two-step verification and has none yet: signs in to the enrolment step while the requirement is on. */
  enrollEmail: "required-mfa@mock.test",
  /** The key the enrolment step shows (and its setup address). */
  enrollSecret: "JBSWY3DPEHPK3PXP",
  /** A company whose people sign in through the company identity provider (the seeded, verified domain). */
  ssoDomain: MOCK_SSO.seededDomain,
  /** The Account Owner of that company: keeps the password sign-in while single sign-on is required. */
  ssoOwnerEmail: MOCK_SSO.ownerEmail,
  /** A member of that company: a correct password is refused while single sign-on is required. */
  ssoMemberEmail: MOCK_SSO.memberEmail,
  /** The six digits the password-reset email carries for that account. */
  resetCode: "246810",
  /** A registration with this address is answered "too many requests" (the limit state). */
  registerLimitedEmail: "limited@mock.test",
  /** A registration with this address is answered "unavailable" (the unreachable state). */
  registerDownEmail: "down@mock.test",
  /** Wrong passwords in a row before the account is locked (the product rule: ten in 15 minutes). */
  maxAttempts: 10,
  lockSeconds: 900,
} as const;

export type MockInviteState = "valid" | "expired" | "used";

export interface MockGuestInvite {
  readonly token: string;
  readonly state: MockInviteState;
  readonly inviterName: string;
  readonly inviterInitials: string;
  readonly orgName: string;
  readonly boardTitle: string;
  /** Guest access: what they may do and until when (ISO day), "viewer" | "commenter" | "editor". */
  readonly level: "viewer" | "commenter" | "editor";
  /** ISO day the access ends. */
  readonly expiresOn: string;
  readonly email: string;
  /** The name the inviter typed, offered as the starting value. */
  readonly name: string;
  /** The invited email already has an account: the page asks to sign in instead. */
  readonly hasAccount: boolean;
  /** The workspace and board the invitation is for. */
  readonly workspaceId: string;
  readonly boardId: string;
  /** Set for a workspace invitation (no board): the role it offers. */
  readonly workspaceRole?: "member" | "guest";
}

const WORKSPACE_ID = "mock-workspace-primary";
const BOARD_ID = "mock-board-erp";

const INVITES: readonly MockGuestInvite[] = [
  {
    token: "invite-erp-guest",
    state: "valid",
    inviterName: "Nguyễn Thu Hà",
    inviterInitials: "HA",
    orgName: "Minh An Group",
    boardTitle: "Triển khai ERP Q4",
    level: "viewer",
    expiresOn: "2027-01-31",
    email: "tuan@doitac-erp.vn",
    name: "Đặng Minh Tuấn",
    hasAccount: false,
    workspaceId: WORKSPACE_ID,
    boardId: BOARD_ID,
  },
  {
    token: "invite-wsp-member",
    state: "valid",
    inviterName: "Nguyễn Thu Hà",
    inviterInitials: "HA",
    orgName: "Minh An Group",
    boardTitle: "Minh An Group",
    level: "viewer",
    expiresOn: "2027-01-31",
    email: "van.anh@doitac-erp.vn",
    name: "Lê Vân Anh",
    hasAccount: false,
    workspaceId: WORKSPACE_ID,
    boardId: "",
    workspaceRole: "member",
  },
  {
    token: "invite-erp-existing",
    state: "valid",
    inviterName: "Lê Hoàng Phúc",
    inviterInitials: "HP",
    orgName: "Minh An Group",
    boardTitle: "Triển khai ERP Q4",
    level: "commenter",
    expiresOn: "2026-12-31",
    email: MOCK_AUTH.personalEmail,
    name: MOCK_AUTH.personalName,
    hasAccount: true,
    workspaceId: WORKSPACE_ID,
    boardId: BOARD_ID,
  },
  {
    token: "invite-erp-expired",
    state: "expired",
    inviterName: "Nguyễn Thu Hà",
    inviterInitials: "HA",
    orgName: "Minh An Group",
    boardTitle: "Triển khai ERP Q4",
    level: "viewer",
    expiresOn: "2026-09-30",
    email: "khach@doitac-erp.vn",
    name: "",
    hasAccount: false,
    workspaceId: WORKSPACE_ID,
    boardId: BOARD_ID,
  },
  {
    token: "invite-erp-used",
    state: "used",
    inviterName: "Nguyễn Thu Hà",
    inviterInitials: "HA",
    orgName: "Minh An Group",
    boardTitle: "Triển khai ERP Q4",
    level: "viewer",
    expiresOn: "2026-12-31",
    email: "da.dung@doitac-erp.vn",
    name: "",
    hasAccount: false,
    workspaceId: WORKSPACE_ID,
    boardId: BOARD_ID,
  },
];

export type MockLoginOutcome =
  | { readonly kind: "signed-in" }
  | { readonly kind: "otp"; readonly challengeToken: string }
  /** The Account requires two-step verification and this person has none: no session, only the enrolment token. */
  | { readonly kind: "enroll"; readonly enrollmentToken: string }
  | { readonly kind: "invalid" }
  /** Too many wrong passwords: the attempt is throttled, not verified. */
  | { readonly kind: "locked"; readonly retryAfterSeconds: number };

export type MockEnrollOutcome =
  | { readonly kind: "started"; readonly mfaMethodId: string }
  | { readonly kind: "invalid-token" };

/** The answer to a second-step code (`identity.mfa.*`); no one is told how many tries are left. */
export type MockOtpOutcome =
  | { readonly kind: "signed-in" }
  | { readonly kind: "invalid" }
  | { readonly kind: "challenge-invalid" };

const OTP_ATTEMPTS = 5;

export class MockAuthDirectory {
  private attempts = new Map<string, number>();
  private lockedUntil = new Map<string, number>();
  private challenges = new Map<string, { email: string; triesLeft: number }>();
  /** The backend's httpOnly MFA challenge cookie: set by a provider sign-in that needs a second step. */
  private mfaChallengeCookie: string | null = null;
  private acceptedInvites = new Set<string>();
  private declinedInvites = new Set<string>();
  private sequence = 0;
  /** The Account's single sign-on setup and the company sign-in round trip. */
  readonly sso = new MockSsoState();
  /** The Account's MFA requirement (`security.require-mfa`) and whether the signed-in person may change it (the Owner). */
  accountMfaRequired = false;
  accountOwner = true;
  /** Required enrolment: token -> wrong codes left; the backend's cookie after a provider sign-in. */
  private enrollments = new Map<string, { triesLeft: number }>();
  private enrollCookie: string | null = null;
  /** One-time codes a native app trades for its session: code -> who may collect it and what happens then. */
  private nativeCodes = new Map<string, MockNativeGrant>();
  /** Native sign-ins the app started and the person has not yet confirmed: flow id -> what it was asked for. */
  private nativeFlows = new Map<string, MockNativeFlow>();

  /**
   * The lock runs on the wall clock: the mock's own clock is frozen at the
   * mockups' Monday morning and would never let a lock end.
   */
  constructor(private readonly nowMs: () => number = wallClockMs) {}

  reset(): void {
    this.attempts.clear();
    this.lockedUntil.clear();
    this.challenges.clear();
    this.mfaChallengeCookie = null;
    this.accountMfaRequired = false;
    this.accountOwner = true;
    this.enrollments.clear();
    this.enrollCookie = null;
    this.nativeCodes.clear();
    this.nativeFlows.clear();
    this.acceptedInvites.clear();
    this.declinedInvites.clear();
    this.sequence = 0;
    this.sso.reset();
  }

  /** How this email signs in. A verified company domain with an Active provider goes to it; everything else uses a password. */
  identify(email: string): {
    method: "password" | "sso";
    sso: MockSsoRoute | null;
  } {
    const sso = this.sso.routeOf(email);
    return { method: sso ? "sso" : "password", sso };
  }

  private secondsLocked(email: string): number {
    const until = this.lockedUntil.get(email);
    if (until === undefined) return 0;
    const left = Math.ceil((until - this.nowMs()) / 1000);
    if (left > 0) return left;
    this.lockedUntil.delete(email);
    this.attempts.delete(email);
    return 0;
  }

  /** Whether the email and password open the account, counting the wrong ones. */
  login(rawEmail: string, password: string): MockLoginOutcome {
    const email = rawEmail.trim().toLowerCase();
    const locked = this.secondsLocked(email);
    if (locked > 0) return { kind: "locked", retryAfterSeconds: locked };
    // The company's people: the Owner and a member, each with a password, until single sign-on is required.
    if (
      (email === MOCK_AUTH.ssoOwnerEmail ||
        email === MOCK_AUTH.ssoMemberEmail) &&
      password === MOCK_AUTH.personalPassword
    ) {
      this.attempts.delete(email);
      return { kind: "signed-in" };
    }
    if (
      email === MOCK_AUTH.enrollEmail &&
      password === MOCK_AUTH.personalPassword &&
      this.accountMfaRequired
    ) {
      this.attempts.delete(email);
      return { kind: "enroll", enrollmentToken: this.issueEnrollmentToken() };
    }
    if (
      email === MOCK_AUTH.enrollEmail &&
      password === MOCK_AUTH.personalPassword
    )
      return { kind: "signed-in" };
    if (
      email === MOCK_AUTH.personalEmail &&
      password === MOCK_AUTH.personalPassword
    ) {
      this.attempts.delete(email);
      const challengeToken = `challenge-${(this.sequence += 1)}`;
      this.challenges.set(challengeToken, { email, triesLeft: OTP_ATTEMPTS });
      return { kind: "otp", challengeToken };
    }
    const failed = (this.attempts.get(email) ?? 0) + 1;
    this.attempts.set(email, failed);
    if (failed >= MOCK_AUTH.maxAttempts) {
      this.lockedUntil.set(email, this.nowMs() + MOCK_AUTH.lockSeconds * 1000);
      return { kind: "locked", retryAfterSeconds: MOCK_AUTH.lockSeconds };
    }
    return { kind: "invalid" };
  }

  /**
   * A provider sign-in for the account that has an authenticator app: the backend keeps the
   * challenge in an httpOnly cookie (never in a URL) and sends the browser to the second step.
   */
  startProviderMfa(): void {
    const challengeToken = `challenge-${(this.sequence += 1)}`;
    this.challenges.set(challengeToken, {
      email: MOCK_AUTH.personalEmail,
      triesLeft: OTP_ATTEMPTS,
    });
    this.mfaChallengeCookie = challengeToken;
  }

  /** What the browser would send back in the challenge cookie; null when there is none (expired or cleared). */
  readMfaChallengeCookie(): string | null {
    return this.mfaChallengeCookie;
  }

  clearMfaChallengeCookie(): void {
    this.mfaChallengeCookie = null;
  }

  /** A new single-use enrolment token (10 minutes in the backend; the mock never ages it). */
  issueEnrollmentToken(): string {
    const token = `enroll-${(this.sequence += 1)}`;
    this.enrollments.set(token, { triesLeft: OTP_ATTEMPTS });
    return token;
  }

  /** The app's start: the flow waits for the person's confirmation in the system browser (one use). */
  openNativeFlow(flow: MockNativeFlow): string {
    const id = `native-flow-${(this.sequence += 1)}`;
    this.nativeFlows.set(id, flow);
    return id;
  }

  takeNativeFlow(id: string): MockNativeFlow | null {
    const flow = this.nativeFlows.get(id) ?? null;
    this.nativeFlows.delete(id);
    return flow;
  }

  /** A finished native sign-in: the code the system browser hands back to the app (one use, bound to its challenge). */
  issueNativeCode(grant: MockNativeGrant): string {
    const code = `native-code-${(this.sequence += 1)}`;
    this.nativeCodes.set(code, grant);
    return code;
  }

  /** Takes a code; it works once, whatever the caller then gets wrong. */
  takeNativeCode(code: string): MockNativeGrant | null {
    const grant = this.nativeCodes.get(code) ?? null;
    this.nativeCodes.delete(code);
    return grant;
  }

  /** A provider sign-in that needs the enrolment step: the token goes into the cookie. */
  startProviderEnrollment(): void {
    this.enrollCookie = this.issueEnrollmentToken();
  }

  /** The token of a body, else the cookie's. */
  private enrollmentToken(body: string | null | undefined): string {
    return body?.trim() ? body.trim() : (this.enrollCookie ?? "");
  }

  startEnrollment(body: string | null | undefined): MockEnrollOutcome {
    return this.enrollments.has(this.enrollmentToken(body))
      ? { kind: "started", mfaMethodId: "mfa-method-required" }
      : { kind: "invalid-token" };
  }

  /** The first code finishes the sign-in; the fifth wrong one kills the token. */
  completeEnrollment(
    body: string | null | undefined,
    code: string,
  ): "done" | "invalid" | "invalid-token" {
    const token = this.enrollmentToken(body);
    const entry = this.enrollments.get(token);
    if (!entry) return "invalid-token";
    if (code.replace(/\s+/g, "") === MOCK_AUTH.otpCode) {
      this.enrollments.delete(token);
      this.enrollCookie = null;
      return "done";
    }
    entry.triesLeft -= 1;
    if (entry.triesLeft <= 0) {
      this.enrollments.delete(token);
      return "invalid-token";
    }
    return "invalid";
  }

  /** The second step: the app's six digits, or a backup code. */
  verifyOtp(challengeToken: string, code: string): MockOtpOutcome {
    const challenge = this.challenges.get(challengeToken);
    if (!challenge) return { kind: "challenge-invalid" };
    const normalised = code.replace(/[\s-]/g, "").toUpperCase();
    if (
      normalised === MOCK_AUTH.otpCode ||
      normalised === MOCK_AUTH.backupCode.replace(/-/g, "")
    ) {
      this.challenges.delete(challengeToken);
      return { kind: "signed-in" };
    }
    challenge.triesLeft -= 1;
    // After the last wrong code the challenge is dead: sign in again.
    if (challenge.triesLeft <= 0) {
      this.challenges.delete(challengeToken);
      return { kind: "challenge-invalid" };
    }
    return { kind: "invalid" };
  }

  invite(token: string): MockGuestInvite | undefined {
    const found = INVITES.find((entry) => entry.token === token);
    if (!found) return undefined;
    if (this.acceptedInvites.has(token) && found.state === "valid")
      return { ...found, state: "used" };
    return found;
  }

  acceptInvite(token: string): "accepted" | "already" | "gone" {
    const invite = INVITES.find((entry) => entry.token === token);
    if (!invite || invite.state !== "valid") return "gone";
    if (this.declinedInvites.has(token)) return "gone";
    if (this.acceptedInvites.has(token)) return "already";
    this.acceptedInvites.add(token);
    return "accepted";
  }

  /** Declining twice is fine; an accepted, expired or used invitation cannot be declined. */
  declineInvite(token: string): boolean {
    const invite = INVITES.find((entry) => entry.token === token);
    if (!invite || invite.state !== "valid") return false;
    if (this.acceptedInvites.has(token)) return false;
    this.declinedInvites.add(token);
    return true;
  }
}
