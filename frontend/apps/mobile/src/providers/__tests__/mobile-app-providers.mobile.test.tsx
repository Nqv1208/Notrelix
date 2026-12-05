import { describe, expect, it, vi } from "vitest";
import type React from "react";

const mocks = vi.hoisted(() => ({
  cleanup: undefined as undefined | (() => void),
  dispose: vi.fn(),
  restore: vi.fn(),
}));

vi.mock("expo-constants", () => ({ default: { deviceName: "Test phone" } }));
vi.mock("@react-native-community/netinfo", () => ({
  default: { addEventListener: vi.fn() },
}));
vi.mock("../../session/native-session-ports", () => ({
  secureVault: { vault: true },
  fileFirstLaunch: { firstLaunch: true },
}));

vi.mock("react", async () => {
  const actual = await vi.importActual<typeof import("react")>("react");
  return {
    ...actual,
    default: actual,
    useMemo: <T,>(factory: () => T) => factory(),
    useEffect: (effect: () => void | (() => void)) => {
      const cleanup = effect();
      mocks.cleanup = typeof cleanup === "function" ? cleanup : undefined;
    },
  };
});

vi.mock("../../shell/device-preferences", () => ({
  devicePreferences: {
    read: () => ({ theme: "system", useCompanyDefault: true }),
  },
}));

vi.mock("@tanstack/react-query", () => ({
  QueryClientProvider: ({ children }: { children: React.ReactNode }) =>
    children,
}));

vi.mock("@notrelix/runtime-mobile", () => ({
  createMobileRuntime: vi.fn(() => ({ runtime: true })),
  createMobileApplicationServices: vi.fn(() => ({
    runtime: { runtime: true, session: { restore: mocks.restore } },
    queryClient: { queryClient: true },
    dispose: mocks.dispose,
  })),
  MobileApplicationServicesProvider: ({
    children,
  }: {
    children: React.ReactNode;
  }) => children,
  MobileRuntimeProvider: ({ children }: { children: React.ReactNode }) =>
    children,
}));

vi.mock("../../config/env", () => ({
  env: {
    mode: "test",
    apiUrl: "https://api.mobile.test",
    realtimeUrl: "wss://realtime.mobile.test",
    appUrl: "https://app.mobile.test",
    releaseSha: "test-sha",
  },
}));

describe("MobileAppProviders", () => {
  it("disposes application services on unmount", async () => {
    const { MobileAppProviders } = await import("../mobile-app-providers");

    MobileAppProviders({ children: null });
    mocks.cleanup?.();

    expect(mocks.dispose).toHaveBeenCalledTimes(1);
  });

  it("builds the runtime on the Keychain and restores the session once at launch", async () => {
    const { MobileAppProviders } = await import("../mobile-app-providers");
    const { createMobileRuntime } = await import("@notrelix/runtime-mobile");

    MobileAppProviders({ children: null });

    expect(createMobileRuntime).toHaveBeenCalledWith(
      expect.anything(),
      expect.objectContaining({
        vault: { vault: true },
        firstLaunch: { firstLaunch: true },
        clientHeaders: { "X-Notrelix-Device": "Test phone" },
      }),
    );
    expect(mocks.restore).toHaveBeenCalled();
  });
});
