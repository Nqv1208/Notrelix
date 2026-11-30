import React, { useEffect, useMemo, type ReactNode } from "react";
import { QueryClientProvider } from "@tanstack/react-query";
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

const fill = { flex: 1 } as const;

export function MobileAppProviders({ children }: { children: ReactNode }) {
  const services = useMemo(() => {
    const runtime = createMobileRuntime(env);
    return createMobileApplicationServices(runtime);
  }, []);

  useEffect(() => {
    return () => {
      void services.dispose();
    };
  }, [services]);

  return (
    <GestureHandlerRootView style={fill}>
      <SafeAreaProvider>
        <ThemeProvider>
          <ToastProvider>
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
