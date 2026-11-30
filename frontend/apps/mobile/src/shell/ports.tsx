import React, {
  createContext,
  useContext,
  useMemo,
  useSyncExternalStore,
  type ReactNode,
} from "react";
import { useMobileRuntime, type MobileRuntime } from "@notrelix/runtime-mobile";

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

/** The API client of the session, as the work screens take it. */
export type ShellClient = MobileRuntime["client"];

export interface ShellPorts {
  /** The session's API client; the work screens read and write through it. */
  readonly client: ShellClient;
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

/** Ports from the live runtime: its API client and its session store. */
export function useRuntimeShellPorts(): ShellPorts {
  const { client, session } = useMobileRuntime();
  return useMemo(
    () => ({ client, api: client.api as unknown as ShellApi, session }),
    [client, session],
  );
}
