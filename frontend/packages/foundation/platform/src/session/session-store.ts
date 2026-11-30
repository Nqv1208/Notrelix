import { AppError } from "@notrelix/kernel";
import type { BearerTransport } from "@notrelix/contracts";

/** The refresh token's home: the Keychain / Keystore on a device, memory in tests. */
export interface RefreshTokenVault {
  read(): Promise<string | null>;
  write(refreshToken: string): Promise<void>;
  clear(): Promise<void>;
}

/**
 * Tells a fresh install from a relaunch. The Keychain survives an uninstall, app storage does not, so the marker
 * lives in app storage: when it is missing the vault is wiped before anything is read from it.
 */
export interface FirstLaunchMarker {
  isFirstLaunch(): Promise<boolean>;
  markLaunched(): Promise<void>;
}

export interface SessionUser {
  readonly id: string;
  readonly email: string;
  readonly name: string;
  readonly avatarUrl: string | null;
}

/** What sign-in and refresh hand the store: the two tokens, the user when the answer carries it. */
export interface SessionTokens {
  readonly accessToken: string;
  readonly refreshToken: string;
  readonly user?: SessionUser | null;
}

/** The one network call that rotates a session. Rejects `auth` when refused, anything else when unreachable. */
export type RefreshExecutor = (refreshToken: string) => Promise<SessionTokens>;
/** Best-effort server-side sign-out; its failure never keeps the person signed in. */
export type RevokeExecutor = (tokens: {
  readonly accessToken: string | null;
  readonly refreshToken: string | null;
}) => Promise<void>;

export type SessionStatus = "restoring" | "signedOut" | "signedIn";
/** Why the person is signed out: they chose to, or the server ended the session. */
export type SignedOutReason = "signed-out" | "expired" | null;

export interface SessionSnapshot {
  readonly status: SessionStatus;
  readonly reason: SignedOutReason;
  readonly user: SessionUser | null;
  /** Changes at every sign-in: a socket opened for the previous person must not be reused. */
  readonly generation: string;
}

export interface SessionStore {
  getSnapshot(): SessionSnapshot;
  subscribe(listener: () => void): () => void;
  getAccessToken(): string | null;
  /** Reads the vault and, when it holds a refresh token, rotates it. Runs once at launch. */
  restore(): Promise<void>;
  /** A sign-in or second step succeeded: keep the tokens and open the session. */
  start(tokens: SessionTokens): Promise<void>;
  /** Single flight: concurrent callers share one network call. */
  refresh(): Promise<void>;
  /** The server ended the session (refresh refused): wipe and go back to sign-in with a notice. */
  expire(): Promise<void>;
  signOut(): Promise<void>;
  /** The token source the contracts client sends and refreshes with. */
  bearerTransport(headers?: Record<string, string>): BearerTransport;
}

export interface SessionStoreDeps {
  readonly vault: RefreshTokenVault;
  readonly firstLaunch: FirstLaunchMarker;
  readonly refresh: RefreshExecutor;
  readonly revoke?: RevokeExecutor;
}

export function createMemoryVault(): RefreshTokenVault {
  let value: string | null = null;
  return {
    read: async () => value,
    write: async (token) => {
      value = token;
    },
    clear: async () => {
      value = null;
    },
  };
}

export const alwaysLaunched: FirstLaunchMarker = {
  isFirstLaunch: async () => false,
  markLaunched: async () => {},
};

export function createSessionStore(deps: SessionStoreDeps): SessionStore {
  let accessToken: string | null = null;
  let refreshToken: string | null = null;
  let counter = 0;
  /** Bumped at every wipe: an answer that comes back after one belongs to a session that is gone. */
  let wipes = 0;
  let snapshot: SessionSnapshot = {
    status: "restoring",
    reason: null,
    user: null,
    generation: "0",
  };
  const listeners = new Set<() => void>();
  let inFlight: Promise<void> | null = null;

  const publish = (next: Partial<SessionSnapshot>) => {
    snapshot = { ...snapshot, ...next };
    listeners.forEach((listener) => listener());
  };

  const clearLocal = async (reason: SignedOutReason) => {
    wipes += 1;
    accessToken = null;
    refreshToken = null;
    publish({ status: "signedOut", reason, user: null });
    await deps.vault.clear().catch(() => {});
  };

  const adopt = async (tokens: SessionTokens) => {
    accessToken = tokens.accessToken;
    refreshToken = tokens.refreshToken;
    // The rotated token is stored before anyone is told: a crash after the answer must not strand the old one.
    await deps.vault.write(tokens.refreshToken).catch(() => {});
  };

  const rotate = async () => {
    const current = refreshToken ?? (await deps.vault.read());
    if (!current) throw new AppError({ kind: "auth", message: "No session." });
    const before = wipes;
    try {
      const next = await deps.refresh(current);
      if (before !== wipes) return;
      await adopt(next);
      if (next.user) publish({ user: next.user });
    } catch (error) {
      // Only the server's refusal ends the session; an unreachable server leaves it for the next try.
      if (error instanceof AppError && error.kind === "auth") {
        await clearLocal("expired");
      }
      throw error;
    }
  };

  const store: SessionStore = {
    getSnapshot: () => snapshot,
    subscribe(listener) {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
    getAccessToken: () => accessToken,

    async restore() {
      if (await deps.firstLaunch.isFirstLaunch()) {
        await deps.vault.clear().catch(() => {});
        await deps.firstLaunch.markLaunched().catch(() => {});
      }
      refreshToken = await deps.vault.read().catch(() => null);
      if (!refreshToken) {
        publish({ status: "signedOut", reason: null });
        return;
      }
      try {
        await store.refresh();
        publish({
          status: "signedIn",
          reason: null,
          generation: String(++counter),
        });
      } catch (error) {
        if (error instanceof AppError && error.kind === "auth") return; // refresh() already signed out
        // Unreachable server: the token is still ours, stay in; the first request refreshes again.
        publish({
          status: "signedIn",
          reason: null,
          generation: String(++counter),
        });
      }
    },

    async start(tokens) {
      await adopt(tokens);
      publish({
        status: "signedIn",
        reason: null,
        user: tokens.user ?? null,
        generation: String(++counter),
      });
    },

    refresh() {
      inFlight ??= rotate().finally(() => {
        inFlight = null;
      });
      return inFlight;
    },

    async expire() {
      await clearLocal("expired");
    },

    async signOut() {
      const held = { accessToken, refreshToken };
      // Local state goes first: the person is out even when the server cannot be reached.
      await clearLocal("signed-out");
      await deps.revoke?.(held).catch(() => {});
    },

    bearerTransport(headers) {
      return {
        getAccessToken: () => accessToken,
        refresh: () => store.refresh(),
        ...(headers ? { headers } : {}),
      };
    },
  };
  return store;
}
