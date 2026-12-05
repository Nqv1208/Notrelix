import React, { createContext, useContext, type ReactNode } from "react";
import {
  createNotrelixClient,
  endpoints,
  type BearerTransport,
  type NotrelixClient,
  type NotrelixClientConfig,
  type SessionExpiredEvent,
} from "@notrelix/contracts";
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
import type { ClockPort, KeyValueStorage } from "@notrelix/platform";
import {
  createAccountSuspensionSignal,
  type AccountSuspensionSignal,
} from "./account-suspension-signal";
import {
  createSessionEventBus,
  type SessionEventBus,
} from "./session-event-bus";
import { createBrowserWebSocketFactory } from "../realtime/browser-websocket-factory";
import { createBrowserKeyValueStorage } from "../storage/browser-key-value-storage";

export {
  createSessionEventBus,
  type SessionEventBus,
  type SessionExpiredEvent,
} from "./session-event-bus";
export {
  useFeatureRuntimeDependencies,
  type FeatureRuntimeDependencies,
} from "./use-feature-runtime-dependencies";
export { createBrowserKeyValueStorage } from "../storage/browser-key-value-storage";

export type { ClockPort, KeyValueStorage } from "@notrelix/platform";

export interface FeatureFlagsPort {
  isEnabled(flag: string): boolean;
  getFlags(): Record<string, boolean>;
}

export interface AppRuntimeFactories {
  readonly fetchImpl?: typeof fetch;
  readonly createApiClient?: (config: NotrelixClientConfig) => NotrelixClient;
  readonly createRealtimeClient?: (url: string) => RealtimeTransport;
  readonly clock?: ClockPort;
  readonly telemetry?: TelemetryPort;
  readonly featureFlags?: FeatureFlagsPort;
  readonly storage?: KeyValueStorage;
  /**
   * Host port for how the session travels. Absent on the web, which keeps httpOnly cookies and CSRF; a native
   * shell (the desktop app) supplies a bearer token source and the client sends it instead.
   */
  readonly bearer?: BearerTransport;
}

export interface AppRuntime {
  readonly api: NotrelixClient;
  readonly realtime: RealtimeTransport;
  readonly sessionEvents: SessionEventBus;
  /** Raised when the producer refuses a write because the Account is Suspended or Closed. */
  readonly accountSuspension: AccountSuspensionSignal;
  readonly clock: ClockPort;
  readonly telemetry: TelemetryPort;
  readonly featureFlags: FeatureFlagsPort;
  readonly storage: KeyValueStorage;
  readonly env: ResolvedRuntimeEnvironment;
  dispose(): Promise<void>;
}

export function createAppRuntime(
  input: RuntimeEnvironmentInput,
  factories: AppRuntimeFactories = {},
): AppRuntime {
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

  const storage: KeyValueStorage =
    factories.storage ?? createBrowserKeyValueStorage(telemetry);

  const sessionEvents = createSessionEventBus((err, ctx) =>
    telemetry.reportError(err, ctx),
  );

  const accountSuspension = createAccountSuspensionSignal();

  const clientConfig: NotrelixClientConfig = {
    baseUrl: resolvedEnv.apiUrl,
    fetchImpl: factories.fetchImpl,
    clock,
    onSessionExpired: (event: SessionExpiredEvent) => {
      sessionEvents.publish(event);
    },
    onAccountSuspended: () => accountSuspension.notify(),
    ...(factories.bearer
      ? { transport: "bearer" as const, bearer: factories.bearer }
      : {}),
  };
  const client = factories.createApiClient
    ? factories.createApiClient(clientConfig)
    : createNotrelixClient(clientConfig);

  const realtimeClient = factories.createRealtimeClient
    ? factories.createRealtimeClient(resolvedEnv.realtimeUrl)
    : new RealtimeClient(resolvedEnv.realtimeUrl, {
        socketFactory: createBrowserWebSocketFactory(),
        telemetry,
        // Close code 4401 (credentials expired/revoked): refresh through the
        // API client's single-flight auth refresh, which a 401 on this
        // authenticated request triggers. A rejected refresh publishes the
        // normal session-expired event.
        refreshSession: async () => {
          await client.api.get(endpoints.auth.profile);
        },
      });

  const featureFlags: FeatureFlagsPort = factories.featureFlags ?? {
    isEnabled: () => false,
    getFlags: () => ({}),
  };

  let disposed = false;

  const runtime: AppRuntime = {
    api: client,
    realtime: realtimeClient,
    sessionEvents,
    accountSuspension,
    clock,
    telemetry,
    featureFlags,
    storage,
    env: resolvedEnv,
    async dispose(): Promise<void> {
      if (disposed) return;
      disposed = true;

      sessionEvents.clear();
      realtimeClient.dispose();
      await telemetry.flush();
    },
  };

  return Object.freeze(runtime);
}

const AppRuntimeContext = createContext<AppRuntime | null>(null);

export function AppRuntimeProvider({
  runtime,
  children,
}: {
  runtime: AppRuntime;
  children: ReactNode;
}) {
  return (
    <AppRuntimeContext.Provider value={runtime}>
      {children}
    </AppRuntimeContext.Provider>
  );
}

export function useAppRuntime(): AppRuntime {
  const context = useContext(AppRuntimeContext);
  if (!context) {
    throw new Error("useAppRuntime must be used within an AppRuntimeProvider");
  }
  return context;
}
