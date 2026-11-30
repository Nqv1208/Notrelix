import React, {
  createContext,
  useContext,
  useMemo,
  type ReactNode,
} from "react";
import type { NotrelixClient } from "@notrelix/contracts";

export interface DocsHost {
  /** The API client of the session (bearer on a phone). */
  readonly client: NotrelixClient;
  readonly workspaceId: string;
  /** Epoch ms; replaced by tests. */
  readonly now: () => number;
}

const DocsHostContext = createContext<DocsHost | null>(null);

export interface DocsHostProviderProps {
  readonly client: NotrelixClient;
  readonly workspaceId: string;
  readonly now?: () => number;
  readonly children: ReactNode;
}

const systemNow = () => Date.now();

/** Gives the reader its API client and workspace; the screens never see the session. */
export function DocsHostProvider({
  client,
  workspaceId,
  now = systemNow,
  children,
}: DocsHostProviderProps): React.ReactNode {
  const host = useMemo<DocsHost>(
    () => ({ client, workspaceId, now }),
    [client, workspaceId, now],
  );
  return (
    <DocsHostContext.Provider value={host}>{children}</DocsHostContext.Provider>
  );
}

export function useDocsHost(): DocsHost {
  const host = useContext(DocsHostContext);
  if (!host) throw new Error("useDocsHost needs a DocsHostProvider");
  return host;
}
