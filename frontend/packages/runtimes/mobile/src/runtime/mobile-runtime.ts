import {
  parseEnv,
  type ResolvedRuntimeEnvironment,
  type RuntimeEnvironmentInput,
} from "@notrelix/kernel";
import {
  ConsoleTelemetryAdapter,
  type TelemetryPort,
} from "@notrelix/observability";
import { RealtimeClient, type RealtimeTransport } from "@notrelix/realtime";
import { createNotrelixClient, type NotrelixClient } from "@notrelix/contracts";
import type { ClockPort } from "@notrelix/platform";
import { createNativeWebSocketFactory } from "../realtime/native-websocket-factory";
import {
  alwaysLaunched,
  createMemoryVault,
  createSessionStore,
  type FirstLaunchMarker,
  type RefreshTokenVault,
  type SessionStore,
} from "../session/session-store";
import {
  createRefreshExecutor,
  createRevokeExecutor,
} from "../session/session-store";

export interface MobileRuntimeFactories {
  clock?: ClockPort;
  telemetry?: TelemetryPort;
  createRealtimeClient?: (url: string) => RealtimeTransport;
  /** Where the refresh token lives. The app passes the Keychain; the default keeps it in memory only. */
  vault?: RefreshTokenVault;
  firstLaunch?: FirstLaunchMarker;
  /** Extra headers of this device (`X-Notrelix-Device`). `X-Notrelix-Client: mobile` is always sent. */
  clientHeaders?: Record<string, string>;
  fetchImpl?: typeof fetch;
}

export interface MobileRuntime {
  readonly realtime: RealtimeTransport;
  readonly clock: ClockPort;
  readonly telemetry: TelemetryPort;
  readonly env: ResolvedRuntimeEnvironment;
  readonly session: SessionStore;
  /** The API client, signed with the session's bearer token. */
  readonly client: NotrelixClient;
  dispose(): Promise<void>;
}

export function createMobileRuntime(
  input: RuntimeEnvironmentInput,
  factories: MobileRuntimeFactories = {},
): MobileRuntime {
  const resolvedEnv = parseEnv(input);

  const clock: ClockPort = factories.clock ?? {
    now: () => new Date(),
    isoNow: () => new Date().toISOString(),
  };

  const telemetry: TelemetryPort =
    factories.telemetry ??
    new ConsoleTelemetryAdapter({
      releaseSha: resolvedEnv.releaseSha,
      environment: resolvedEnv.mode,
    });

  const clientHeaders = {
    ...factories.clientHeaders,
    "X-Notrelix-Client": "mobile",
  };
  const http = {
    baseUrl: resolvedEnv.apiUrl,
    headers: clientHeaders,
    ...(factories.fetchImpl ? { fetchImpl: factories.fetchImpl } : {}),
  };
  const session = createSessionStore({
    vault: factories.vault ?? createMemoryVault(),
    firstLaunch: factories.firstLaunch ?? alwaysLaunched,
    refresh: createRefreshExecutor(http),
    revoke: createRevokeExecutor(http),
  });
  const client = createNotrelixClient({
    baseUrl: resolvedEnv.apiUrl,
    transport: "bearer",
    bearer: session.bearerTransport(clientHeaders),
    ...(factories.fetchImpl ? { fetchImpl: factories.fetchImpl } : {}),
  });

  const realtimeClient = factories.createRealtimeClient
    ? factories.createRealtimeClient(resolvedEnv.realtimeUrl)
    : new RealtimeClient(resolvedEnv.realtimeUrl, {
        socketFactory: createNativeWebSocketFactory(() => ({
          ...clientHeaders,
          ...(session.getAccessToken()
            ? { Authorization: `Bearer ${session.getAccessToken()}` }
            : {}),
        })),
        refreshSession: () => session.refresh(),
        telemetry,
      });

  let disposed = false;

  const runtime: MobileRuntime = {
    realtime: realtimeClient,
    clock,
    telemetry,
    env: resolvedEnv,
    session,
    client,
    async dispose(): Promise<void> {
      if (disposed) return;
      disposed = true;

      realtimeClient.dispose();
      await telemetry.flush();
    },
  };

  return Object.freeze(runtime);
}
