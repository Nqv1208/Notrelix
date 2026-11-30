/**
 * What the sign-in flow needs from the backend. P0 ships a local fake; the
 * session work swaps in a gateway backed by the real API without touching the
 * screen or the flow.
 */
export interface Workspace {
  readonly id: string;
  readonly name: string;
}

export type SignInFailure =
  "invalid_email" | "invalid_credentials" | "invalid_code" | "network";

export class SignInError extends Error {
  constructor(readonly failure: SignInFailure) {
    super(failure);
    this.name = "SignInError";
  }
}

export interface SignInGateway {
  /** Looks the email up; rejects with `invalid_email` when it cannot sign in. */
  identify(email: string): Promise<void>;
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
}

const WORKSPACES: readonly Workspace[] = [
  { id: "ws-product", name: "Notrelix Product" },
  { id: "ws-design", name: "Thiết kế & Nghiên cứu" },
];

const wait = (ms: number) =>
  ms > 0
    ? new Promise<void>((resolve) => setTimeout(resolve, ms))
    : Promise.resolve();

/**
 * Local stand-in: any email works, a password under 8 characters is wrong,
 * and the code `000000` is rejected. Everything else succeeds.
 */
export function createFakeSignInGateway(delayMs = 500): SignInGateway {
  return {
    async identify() {
      await wait(delayMs);
    },
    async signIn(_email, password) {
      await wait(delayMs);
      if (password.length < 8) throw new SignInError("invalid_credentials");
      return { requiresCode: true, workspaces: WORKSPACES };
    },
    async verifyCode({ code }) {
      await wait(delayMs);
      if (code === "000000") throw new SignInError("invalid_code");
      return { workspaces: WORKSPACES };
    },
  };
}
