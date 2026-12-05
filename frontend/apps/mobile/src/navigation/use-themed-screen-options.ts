import { useMemo, type ComponentProps } from "react";
import type { Stack } from "expo-router";
import { useTheme } from "@notrelix/ui-mobile";

type StackScreenOptions = NonNullable<
  ComponentProps<typeof Stack>["screenOptions"]
>;

/** Header and content colours for a stack, from the active theme. */
export function useThemedScreenOptions(): Exclude<
  StackScreenOptions,
  (...args: never[]) => unknown
> {
  const theme = useTheme();
  return useMemo(
    () => ({
      headerStyle: { backgroundColor: theme.colors.canvas },
      headerTintColor: theme.colors.text,
      headerTitleStyle: { fontFamily: theme.text.subheading.fontFamily },
      contentStyle: { backgroundColor: theme.colors.canvas },
    }),
    [theme],
  );
}
