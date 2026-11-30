import { invoke } from "@tauri-apps/api/core";
import type { RefreshTokenVault } from "@notrelix/platform/session";

export type InvokeFn = <T>(
  command: string,
  args?: Record<string, unknown>,
) => Promise<T>;

/** What the Rust side rejects with: `invalid` (refused before storing) or `unavailable` (the keychain failed). */
export interface VaultFailure {
  readonly kind: "invalid" | "unavailable";
  readonly message: string;
}

/**
 * The refresh token's home on the desktop: the OS keychain behind the `vault_*` commands (Rust `keyring`).
 * The access token never goes here; it stays in memory.
 */
export function createDesktopVault(
  invokeImpl: InvokeFn = invoke,
): RefreshTokenVault {
  return {
    read: () => invokeImpl<string | null>("vault_read"),
    write: (refreshToken) => invokeImpl<void>("vault_write", { refreshToken }),
    clear: () => invokeImpl<void>("vault_clear"),
  };
}
