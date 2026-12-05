import { AppError } from "@notrelix/kernel";
import type {
  RefreshExecutor,
  RevokeExecutor,
  SessionTokens,
  SessionUser,
} from "./session-store";

/** `Identity.Auth.Login` / `RefreshToken` / `VerifyChallenge` answer for a native client. */
interface SessionWire {
  readonly accessToken?: string | null;
  readonly refreshToken?: string | null;
  readonly user?: {
    readonly id?: string;
    readonly email?: string | null;
    readonly name?: string | null;
    readonly avatarUrl?: string | null;
  } | null;
}

export interface SessionHttpConfig {
  readonly baseUrl: string;
  /** Always carries `X-Notrelix-Client: mobile` (and the device name). */
  readonly headers: Readonly<Record<string, string>>;
  readonly fetchImpl?: typeof fetch;
}

const toUser = (wire: SessionWire["user"]): SessionUser | null =>
  wire?.id
    ? {
        id: wire.id,
        email: wire.email ?? "",
        name: wire.name ?? "",
        avatarUrl: wire.avatarUrl ?? null,
      }
    : null;

/** Reads a login, second-step or refresh answer into tokens; null when it carries none (a second step is due). */
export function toSessionTokens(wire: SessionWire): SessionTokens | null {
  if (!wire.accessToken || !wire.refreshToken) return null;
  return {
    accessToken: wire.accessToken,
    refreshToken: wire.refreshToken,
    user: toUser(wire.user),
  };
}

/** The refresh call, made outside the API client so the client can lean on it without recursion. */
export function createRefreshExecutor(
  config: SessionHttpConfig,
): RefreshExecutor {
  const fetchImpl = config.fetchImpl ?? globalThis.fetch.bind(globalThis);
  return async (refreshToken) => {
    let response: Response;
    try {
      response = await fetchImpl(`${config.baseUrl}/auth/refresh`, {
        method: "POST",
        credentials: "omit",
        headers: { "Content-Type": "application/json", ...config.headers },
        body: JSON.stringify({ refreshToken }),
      });
    } catch (cause) {
      throw new AppError({
        kind: "network",
        message: "Network error during session refresh.",
        cause,
      });
    }
    // Only a 401 (invalid, expired or replayed token) ends the session; a limit or a fault keeps it.
    if (response.status === 401) {
      throw new AppError({
        kind: "auth",
        status: 401,
        message: "Session expired. Please sign in again.",
      });
    }
    if (!response.ok) {
      throw new AppError({
        kind: "server",
        status: response.status,
        message: "The session could not be refreshed right now.",
      });
    }
    const tokens = toSessionTokens(
      (await response.json().catch(() => ({}))) as SessionWire,
    );
    if (!tokens) {
      throw new AppError({
        kind: "server",
        status: response.status,
        message: "The refresh answer carried no tokens.",
      });
    }
    return tokens;
  };
}

export function createRevokeExecutor(
  config: SessionHttpConfig,
): RevokeExecutor {
  const fetchImpl = config.fetchImpl ?? globalThis.fetch.bind(globalThis);
  return async ({ accessToken, refreshToken }) => {
    await fetchImpl(`${config.baseUrl}/auth/logout`, {
      method: "POST",
      credentials: "omit",
      headers: {
        "Content-Type": "application/json",
        ...config.headers,
        ...(accessToken ? { Authorization: `Bearer ${accessToken}` } : {}),
      },
      body: JSON.stringify(refreshToken ? { refreshToken } : {}),
    });
  };
}
