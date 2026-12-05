import React from "react";
import { Stack } from "expo-router";
import { useTheme } from "@notrelix/ui-mobile";
import { RootHeader } from "./root-header";

/** The stack inside one tab: the tab root wears the shell header, screens pushed on it bring their own. */
export function TabStack(): React.ReactNode {
  const theme = useTheme();
  return (
    <Stack
      screenOptions={{
        contentStyle: { backgroundColor: theme.colors.canvas },
        headerStyle: { backgroundColor: theme.colors.canvas },
        headerTintColor: theme.colors.text,
      }}
    >
      <Stack.Screen name="index" options={{ header: () => <RootHeader /> }} />
    </Stack>
  );
}
