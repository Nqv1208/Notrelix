import * as reactNative from "react-native";
import * as reanimated from "react-native-reanimated";
import * as haptics from "expo-haptics";

export const { __emitKeyboard } = reactNative as unknown as {
  __emitKeyboard: (kind: "show" | "hide") => void;
};
export const { __setReducedMotion } = reanimated as unknown as {
  __setReducedMotion: (value: boolean) => void;
};
export const { __haptics } = haptics as unknown as { __haptics: string[] };
