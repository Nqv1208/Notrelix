import {
  alwaysLaunched,
  createRefreshExecutor,
  createRevokeExecutor,
  createSessionStore,
  type SessionStore,
} from "@notrelix/platform/session";
import type { BearerTransport } from "@notrelix/contracts";
import { createDesktopVault, type InvokeFn } from "./vault";

export const DESKTOP_CLIENT_HEADER = "X-Notrelix-Client";
export const DESKTOP_DEVICE_HEADER = "X-Notrelix-Device";

export interface DesktopSessionConfig {
  /** The API root, the same value the web client uses (`.../api/v1`). */
  readonly baseUrl: string;
  /** Shown in the account's session list; the server sanitizes and caps it. */
  readonly deviceName?: string;
  readonly fetchImpl?: typeof fetch;
  readonly invokeImpl?: InvokeFn;
}

export interface DesktopSession {
  readonly store: SessionStore;
  /** The token source for `createNotrelixClient({ transport: "bearer", bearer })` or a host port. */
  readonly bearer: BearerTransport;
}

/**
 * The desktop's session: the shared single-flight session store, the refresh token in the OS keychain and the
 * bearer transport with `X-Notrelix-Client: desktop`. The keychain and the app data both outlive an uninstall on
 * desktop, so no first-launch marker is needed (unlike a phone, where only the keychain does).
 */
export function createDesktopSession(
  config: DesktopSessionConfig,
): DesktopSession {
  const headers: Record<string, string> = {
    [DESKTOP_CLIENT_HEADER]: "desktop",
    ...(config.deviceName
      ? { [DESKTOP_DEVICE_HEADER]: config.deviceName }
      : {}),
  };
  const http = {
    baseUrl: config.baseUrl,
    headers,
    ...(config.fetchImpl ? { fetchImpl: config.fetchImpl } : {}),
  };
  const store = createSessionStore({
    vault: createDesktopVault(config.invokeImpl),
    firstLaunch: alwaysLaunched,
    refresh: createRefreshExecutor(http),
    revoke: createRevokeExecutor(http),
  });
  return { store, bearer: store.bearerTransport(headers) };
}
