import React, {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from "react";
import { AccessibilityInfo, Pressable, View } from "react-native";
import Animated, { FadeInDown, FadeOutDown } from "react-native-reanimated";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useTheme } from "../theme/theme-provider";
import { Text } from "./text";

export interface ToastOptions {
  readonly message: string;
  readonly tone?: "neutral" | "success" | "danger";
  readonly action?: { readonly label: string; readonly onPress: () => void };
  /** Milliseconds on screen; defaults to 4000 (8000 with an action). */
  readonly durationMs?: number;
}

export interface ToastApi {
  readonly show: (toast: ToastOptions) => void;
  readonly dismiss: () => void;
}

const ToastContext = createContext<ToastApi>({
  show: () => {},
  dismiss: () => {},
});

export function useToast(): ToastApi {
  return useContext(ToastContext);
}

export interface ToastProviderProps {
  readonly children: ReactNode;
  /** Distance above the bottom edge, e.g. the tab bar height. */
  readonly bottomOffset?: number;
}

/** Holds one toast at a time (a new one replaces the current) and hosts it. */
export function ToastProvider({
  children,
  bottomOffset = 0,
}: ToastProviderProps): React.ReactNode {
  const [current, setCurrent] = useState<
    (ToastOptions & { id: number }) | null
  >(null);
  const counter = useRef(0);
  const dismiss = useCallback(() => setCurrent(null), []);
  const show = useCallback((toast: ToastOptions) => {
    counter.current += 1;
    setCurrent({ ...toast, id: counter.current });
  }, []);
  const api = useMemo(() => ({ show, dismiss }), [show, dismiss]);
  return (
    <ToastContext.Provider value={api}>
      {children}
      <ToastHost
        toast={current}
        onDismiss={dismiss}
        bottomOffset={bottomOffset}
      />
    </ToastContext.Provider>
  );
}

export interface ToastHostProps {
  readonly toast: (ToastOptions & { id: number }) | null;
  readonly onDismiss: () => void;
  readonly bottomOffset?: number;
}

export function ToastHost({
  toast,
  onDismiss,
  bottomOffset = 0,
}: ToastHostProps): React.ReactNode {
  const theme = useTheme();
  const insets = useSafeAreaInsets();
  const id = toast?.id;
  const duration = toast?.durationMs ?? (toast?.action ? 8000 : 4000);
  const message = toast?.message;
  useEffect(() => {
    if (id === undefined || message === undefined) return;
    AccessibilityInfo.announceForAccessibility(message);
    const timer = setTimeout(onDismiss, duration);
    return () => clearTimeout(timer);
  }, [id, message, duration, onDismiss]);
  if (!toast) return null;
  const tone = toast.tone ?? "neutral";
  const accent = {
    neutral: theme.colors.onInverse,
    success: theme.colors.successText,
    danger: theme.colors.dangerText,
  }[tone];
  return (
    <View
      pointerEvents="box-none"
      style={{
        position: "absolute",
        left: theme.spacing[4],
        right: theme.spacing[4],
        bottom: insets.bottom + bottomOffset + theme.spacing[4],
      }}
    >
      <Animated.View
        key={toast.id}
        entering={FadeInDown.duration(180)}
        exiting={FadeOutDown.duration(140)}
        accessibilityRole={tone === "danger" ? "alert" : undefined}
        accessibilityLiveRegion="polite"
        style={{
          minHeight: theme.sizes.touchTarget + 4,
          flexDirection: "row",
          alignItems: "center",
          gap: theme.spacing[3],
          paddingLeft: theme.spacing[4],
          borderRadius: theme.radius.lg,
          backgroundColor: theme.colors.inverse,
          borderWidth: theme.borderWidth.control,
          borderColor: theme.colors.lineStrong,
        }}
      >
        <View style={{ flex: 1, paddingVertical: theme.spacing[3] }}>
          <Text
            variant="label"
            style={{
              color: tone === "neutral" ? theme.colors.onInverse : accent,
            }}
          >
            {toast.message}
          </Text>
        </View>
        {toast.action ? (
          <Pressable
            accessibilityRole="button"
            accessibilityLabel={toast.action.label}
            onPress={() => {
              toast.action?.onPress();
              onDismiss();
            }}
            style={{
              minHeight: theme.sizes.touchTarget,
              justifyContent: "center",
              paddingHorizontal: theme.spacing[4],
            }}
          >
            <Text
              variant="label"
              style={{
                color: theme.colors.onInverse,
                textDecorationLine: "underline",
              }}
            >
              {toast.action.label}
            </Text>
          </Pressable>
        ) : null}
      </Animated.View>
    </View>
  );
}
