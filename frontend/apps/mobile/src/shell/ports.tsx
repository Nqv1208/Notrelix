import React, {
  createContext,
  useContext,
  useMemo,
  useSyncExternalStore,
  type ReactNode,
} from "react";
import { useMobileRuntime } from "@notrelix/runtime-mobile";
import { SHELL_PREVIEW, createPreviewPorts } from "./preview-ports";

/** What the shell needs from the API client: a typed GET (the contracts client's `api.get`). */
export interface ShellApi {
  get<T>(
    path: string,
    options?: { skipGlobalErrorToast?: boolean },
  ): Promise<T>;
}

export interface ShellUser {
  readonly id: string;
  readonly name: string;
  readonly email: string;
}

export type ShellSessionStatus = "restoring" | "signedOut" | "signedIn";

export interface ShellSessionSnapshot {
  readonly status: ShellSessionStatus;
  readonly user: ShellUser | null;
}

/** The session surface the shell reads: the snapshot, a subscription, and sign-out. */
export interface ShellSession {
  getSnapshot(): ShellSessionSnapshot;
  subscribe(listener: () => void): () => void;
  signOut(): Promise<void>;
}

export interface ShellPorts {
  readonly api: ShellApi;
  readonly session: ShellSession;
}

const ShellPortsContext = createContext<ShellPorts | null>(null);

export function ShellPortsProvider({
  ports,
  children,
}: {
  ports: ShellPorts;
  children: ReactNode;
}): React.ReactNode {
  return (
    <ShellPortsContext.Provider value={ports}>
      {children}
    </ShellPortsContext.Provider>
  );
}

export function useShellPorts(): ShellPorts {
  const ports = useContext(ShellPortsContext);
  if (!ports) throw new Error("useShellPorts needs a ShellPortsProvider");
  return ports;
}

export function useShellSession(): ShellSessionSnapshot {
  const { session } = useShellPorts();
  return useSyncExternalStore(
    session.subscribe,
    session.getSnapshot,
    session.getSnapshot,
  );
}

const SIGNED_OUT: ShellSession = {
  getSnapshot: (() => {
    const snapshot: ShellSessionSnapshot = { status: "signedOut", user: null };
    return () => snapshot;
  })(),
  subscribe: () => () => {},
  signOut: async () => {},
};

/**
 * Ports from the live runtime. The runtime's session and API client arrive with the sign-in work;
 * until they are there the shell reads as signed out, so the guard sends the person to sign-in.
 */
const NO_API: ShellApi = {
  get: () => Promise.reject(new Error("The API client is not ready")),
};

const PREVIEW_PORTS = SHELL_PREVIEW ? createPreviewPorts() : null;

export function useRuntimeShellPorts(): ShellPorts {
  const runtime = useMobileRuntime() as unknown as {
    client?: { api?: ShellApi };
    session?: ShellSession;
  };
  const api = runtime.client?.api ?? NO_API;
  const session = runtime.session ?? SIGNED_OUT;
  const live = useMemo(() => ({ api, session }), [api, session]);
  return PREVIEW_PORTS ?? live;
}
