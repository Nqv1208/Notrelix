/**
 * Typed handles on the test doubles that the mobile vitest config aliases in
 * place of native modules (see tooling/testing/*-mock.ts).
 */
import * as reactNative from "react-native";
import * as haptics from "expo-haptics";
import * as reanimated from "react-native-reanimated";
import * as swipeable from "react-native-gesture-handler/ReanimatedSwipeable";

export const { __announcements, __setColorScheme } = reactNative as unknown as {
  __announcements: string[];
  __setColorScheme: (scheme: "light" | "dark" | null) => void;
};
export const { __haptics } = haptics as unknown as { __haptics: string[] };
export const { __lastSwipeable } = swipeable as unknown as {
  __lastSwipeable: { props: Record<string, unknown> | null };
};
export const { __springs, __setReducedMotion } = reanimated as unknown as {
  __springs: unknown[];
  __setReducedMotion: (value: boolean) => void;
};
