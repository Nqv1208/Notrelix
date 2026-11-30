import React, {
  createContext,
  useContext,
  useMemo,
  type ReactNode,
} from "react";
import type { NotrelixClient } from "@notrelix/contracts";
import {
  WorkManagementServicesProvider,
  createWorkManagementServices,
  type WorkManagementServices,
} from "@notrelix/work-management-state";

/** The signed-in person the work screens speak to ("Chào buổi sáng, Hà"). */
export interface WorkViewer {
  readonly id: string;
  readonly name: string;
}

export interface WorkHost {
  /** The API client of the session (bearer on a phone). */
  readonly client: NotrelixClient;
  readonly workspaceId: string;
  readonly viewer: WorkViewer;
  /** Epoch ms; replaced by tests. */
  readonly now: () => number;
}

const WorkHostContext = createContext<WorkHost | null>(null);

export interface WorkHostProviderProps {
  readonly client: NotrelixClient;
  readonly workspaceId: string;
  readonly viewer: WorkViewer;
  readonly now?: () => number;
  /** Replaces the services built from `client` (tests and the dev fixtures). */
  readonly services?: WorkManagementServices;
  readonly children: ReactNode;
}

const systemNow = () => Date.now();

/**
 * Gives the work screens their API client, workspace and viewer, and builds the
 * Work Management services every shared hook reads. The app mounts it once per
 * signed-in workspace; the screens never see the session.
 */
export function WorkHostProvider({
  client,
  workspaceId,
  viewer,
  now = systemNow,
  services: given,
  children,
}: WorkHostProviderProps): React.ReactNode {
  const host = useMemo<WorkHost>(
    () => ({ client, workspaceId, viewer, now }),
    [client, workspaceId, viewer, now],
  );
  const services = useMemo(
    () => given ?? createWorkManagementServices(client),
    [client, given],
  );
  return (
    <WorkHostContext.Provider value={host}>
      <WorkManagementServicesProvider services={services}>
        {children}
      </WorkManagementServicesProvider>
    </WorkHostContext.Provider>
  );
}

export function useWorkHost(): WorkHost {
  const host = useContext(WorkHostContext);
  if (!host) throw new Error("useWorkHost needs a WorkHostProvider");
  return host;
}
