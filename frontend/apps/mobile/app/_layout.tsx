import React, { useEffect } from "react";
import { StatusBar } from "react-native";
import { Stack } from "expo-router";
import * as SplashScreen from "expo-splash-screen";
import { useTheme } from "@notrelix/ui-mobile";
import { useNotrelixFonts } from "@notrelix/ui-mobile/fonts";
import { useThemedScreenOptions } from "../src/navigation/use-themed-screen-options";
import { MobileAppProviders } from "../src/providers/mobile-app-providers";

// Keep the splash up until the fonts are ready, so text never flashes in the system font.
void SplashScreen.preventAutoHideAsync();

function ThemedStack() {
  const theme = useTheme();
  const screenOptions = useThemedScreenOptions();
  return (
    <>
      <StatusBar barStyle={theme.dark ? "light-content" : "dark-content"} />
      <Stack screenOptions={screenOptions}>
        <Stack.Screen name="index" options={{ title: "Notrelix" }} />
        <Stack.Screen name="sign-in" options={{ headerShown: false }} />
        <Stack.Screen name="sign-up" options={{ title: "Sign Up" }} />
        <Stack.Screen
          name="workspaces/[workspaceId]"
          options={{ headerShown: false }}
        />
        <Stack.Screen name="dev/gallery" options={{ title: "Gallery" }} />
      </Stack>
    </>
  );
}

export default function RootLayout() {
  const [fontsLoaded, fontError] = useNotrelixFonts();
  const ready = fontsLoaded || fontError !== null;

  useEffect(() => {
    if (ready) void SplashScreen.hideAsync();
  }, [ready]);

  if (!ready) return null;
  return (
    <MobileAppProviders>
      <ThemedStack />
    </MobileAppProviders>
  );
}
