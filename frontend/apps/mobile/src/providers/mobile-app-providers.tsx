import React, { useEffect, useMemo, type ReactNode } from "react";
import { QueryClientProvider } from "@tanstack/react-query";
import { AppState, Platform } from "react-native";
import Constants from "expo-constants";
import NetInfo from "@react-native-community/netinfo";
import { GestureHandlerRootView } from "react-native-gesture-handler";
import { SafeAreaProvider } from "react-native-safe-area-context";
import { ThemeProvider, ToastProvider } from "@notrelix/ui-mobile";
import {
  createMobileRuntime,
  MobileRuntimeProvider,
  MobileApplicationServicesProvider,
  createMobileApplicationServices,
} from "@notrelix/runtime-mobile";
import { env } from "../config/env";
import { fileFirstLaunch, secureVault } from "../session/native-session-ports";
import { devicePreferences } from "../shell/device-preferences";
import { effectivePreference } from "../shell/preferences-storage";
import { TAB_BAR_HEIGHT } from "../shell/work-navigation";

const fill = { flex: 1 } as const;

export function MobileAppProviders({ children }: { children: ReactNode }) {
  const services = useMemo(() => {
    const runtime = createMobileRuntime(env, {
      vault: secureVault,
      firstLaunch: fileFirstLaunch,
      clientHeaders: {
        "X-Notrelix-Device": Constants.deviceName ?? Platform.OS,
      },
    });
    return createMobileApplicationServices(runtime, {
      appState: AppState,
      netInfo: NetInfo,
    });
  }, []);

  // Read the Keychain once at launch: the bootstrap screen shows until this settles.
  useEffect(() => {
    void services.runtime.session.restore();
  }, [services]);

  useEffect(() => {
    return () => {
      void services.dispose();
    };
  }, [services]);

  return (
    <GestureHandlerRootView style={fill}>
      <SafeAreaProvider>
        <ThemeProvider
          initialPreference={effectivePreference(devicePreferences.read())}
        >
          <ToastProvider bottomOffset={TAB_BAR_HEIGHT}>
            <MobileApplicationServicesProvider services={services}>
              <QueryClientProvider client={services.queryClient}>
                <MobileRuntimeProvider runtime={services.runtime}>
                  {children}
                </MobileRuntimeProvider>
              </QueryClientProvider>
            </MobileApplicationServicesProvider>
          </ToastProvider>
        </ThemeProvider>
      </SafeAreaProvider>
    </GestureHandlerRootView>
  );
}
