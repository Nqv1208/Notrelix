import {
  SignInError,
  type SignInFailure,
  type SignInGateway,
  type Workspace,
} from "../auth/sign-in-gateway";

export const WORKSPACES: readonly Workspace[] = [
  { id: "ws-product", name: "Minh An Group", memberCount: 128 },
  { id: "ws-retail", name: "Minh An Retail", memberCount: 46 },
];

const wait = (ms: number) =>
  ms > 0
    ? new Promise<void>((resolve) => setTimeout(resolve, ms))
    : Promise.resolve();

/**
 * Scripted stand-in: a password under 8 characters is wrong, the code `000000` is rejected, everything else
 * succeeds. `workspaces` sets what the sign-in lists; `delayMs` keeps a call pending long enough to see it busy.
 */
export type FakeSignInGateway = SignInGateway & { readonly calls: string[] };

export function createFakeGateway(
  options: {
    delayMs?: number;
    workspaces?: readonly Workspace[];
    code?: boolean;
    /** What a provider sign-in ends with: a session (default), the second step, a failure, or the closed browser. */
    provider?: "ok" | "code" | "closed" | SignInFailure;
  } = {},
): FakeSignInGateway {
  const delay = options.delayMs ?? 0;
  const workspaces = options.workspaces ?? WORKSPACES;
  const calls: string[] = [];
  return {
    calls,
    async identify(email) {
      calls.push(`identify:${email}`);
      await wait(delay);
    },
    async signIn(email, password) {
      calls.push(`signIn:${email}`);
      await wait(delay);
      if (password.length < 8) throw new SignInError("invalid_credentials");
      const requiresCode = options.code ?? true;
      return { requiresCode, workspaces: requiresCode ? [] : workspaces };
    },
    async verifyCode({ code, recovery }) {
      calls.push(`verify:${code}:${recovery}`);
      await wait(delay);
      if (code === "000000") throw new SignInError("invalid_code");
      return { workspaces };
    },
    async signInWithProvider(provider, email) {
      calls.push(`provider:${provider}:${email}`);
      await wait(delay);
      const outcome = options.provider ?? "ok";
      if (outcome === "closed") return null;
      if (outcome === "code") return { requiresCode: true, workspaces: [] };
      if (outcome !== "ok") throw new SignInError(outcome);
      return { requiresCode: false, workspaces };
    },
    async forgotPassword(email) {
      calls.push(`forgot:${email}`);
      await wait(delay);
    },
    async signOut() {
      calls.push("signOut");
    },
  };
}
