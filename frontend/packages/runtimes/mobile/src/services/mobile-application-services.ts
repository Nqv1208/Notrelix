import type { QueryClient } from "@tanstack/react-query";
import { createQueryClient } from "@notrelix/query";
import type { MobileRuntime } from "../runtime/mobile-runtime";
import {
  createMobileWorkspaceLifecycle,
  type MobileWorkspaceLifecycle,
} from "../runtime/mobile-workspace-lifecycle";
import {
  bindAppLifecycle,
  bindRealtimeToSession,
  type AppStatePort,
  type NetInfoPort,
} from "../session/app-lifecycle";

export interface MobileApplicationServices {
  readonly runtime: MobileRuntime;
  readonly queryClient: QueryClient;
  readonly workspaceLifecycle: MobileWorkspaceLifecycle;
  dispose(): Promise<void>;
}

export interface MobilePlatformPorts {
  readonly appState: AppStatePort;
  readonly netInfo: NetInfoPort;
}

export function createMobileApplicationServices(
  runtime: MobileRuntime,
  platform?: MobilePlatformPorts,
): MobileApplicationServices {
  const queryClient = createQueryClient();
  const workspaceLifecycle = createMobileWorkspaceLifecycle({
    queryClient,
    realtime: runtime.realtime,
  });

  const detach = [
    bindRealtimeToSession(runtime.session, runtime.realtime),
    ...(platform ? [bindAppLifecycle(platform)] : []),
  ];

  return {
    runtime,
    queryClient,
    workspaceLifecycle,
    async dispose() {
      detach.forEach((off) => off());
      queryClient.clear();
      await runtime.dispose();
    },
  };
}
