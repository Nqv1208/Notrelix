import React from "react";

type Props = Record<string, unknown> & { children?: React.ReactNode };

const host =
  (tag: string) =>
  ({ children, ...props }: Props) =>
    React.createElement(tag, props, children);

export const View = host("div");
export const Text = host("span");
export const ScrollView = host("scroll-view");
export const Image = host("img");
export const RefreshControl = host("refresh-control");

/** Renders every item (no windowing) with its header, footer and empty parts. */
export const FlatList = ({
  data,
  renderItem,
  keyExtractor,
  ListHeaderComponent,
  ListFooterComponent,
  ListEmptyComponent,
  refreshControl,
  ...props
}: Props & {
  data?: readonly unknown[];
  renderItem: (info: { item: unknown; index: number }) => React.ReactNode;
  keyExtractor?: (item: unknown, index: number) => string;
  ListHeaderComponent?: React.ReactNode;
  ListFooterComponent?: React.ReactNode;
  ListEmptyComponent?: React.ReactNode;
  refreshControl?: React.ReactNode;
}) =>
  React.createElement(
    "scroll-view",
    props,
    refreshControl,
    ListHeaderComponent,
    (data ?? []).length === 0
      ? ListEmptyComponent
      : (data ?? []).map((item, index) =>
          React.createElement(
            React.Fragment,
            { key: keyExtractor ? keyExtractor(item, index) : index },
            renderItem({ item, index }),
          ),
        ),
    ListFooterComponent,
  );
export const ActivityIndicator = host("activity-indicator");
export const TouchableOpacity = (props: Record<string, unknown>) =>
  React.createElement("button", props);
export const TextInput = (props: Record<string, unknown>) =>
  React.createElement("input", props);

/** Like RN: `style` and `children` may be functions of the press state. */
export const Pressable = ({ style, children, ...props }: Props) =>
  React.createElement(
    "button",
    {
      ...props,
      style:
        typeof style === "function"
          ? (style as (s: { pressed: boolean }) => unknown)({ pressed: false })
          : style,
    },
    typeof children === "function"
      ? (children as (s: { pressed: boolean }) => React.ReactNode)({
          pressed: false,
        })
      : children,
  );

/** Renders its children only while `visible`, like a presented modal. */
export const KeyboardAvoidingView = host("keyboard-avoiding-view");

/** Test control: fire keyboard events with `__emitKeyboard("show")`. */
const keyboardListeners: Record<string, Array<() => void>> = {};
export const __emitKeyboard = (kind: "show" | "hide") =>
  (keyboardListeners[kind] ?? []).forEach((listener) => listener());
export const Keyboard = {
  addListener: (event: string, listener: () => void) => {
    const kind = event.endsWith("Show") ? "show" : "hide";
    (keyboardListeners[kind] ??= []).push(listener);
    return {
      remove: () => {
        keyboardListeners[kind] = (keyboardListeners[kind] ?? []).filter(
          (l) => l !== listener,
        );
      },
    };
  },
  dismiss: () => {},
};

export const AppState = {
  addEventListener: (_type: string, _listener: (state: string) => void) => ({
    remove: () => {},
  }),
};

export const Modal = ({ visible, children, ...props }: Props) =>
  visible ? React.createElement("modal", props, children) : null;

const flatten = (style: unknown): Record<string, unknown> =>
  Array.isArray(style)
    ? Object.assign({}, ...style.map(flatten))
    : ((style as Record<string, unknown> | null | false | undefined) ?? {});

export const StyleSheet = {
  create: <T extends Record<string, unknown>>(styles: T): T => styles,
  flatten,
  absoluteFill: {
    position: "absolute",
    top: 0,
    left: 0,
    right: 0,
    bottom: 0,
  },
  hairlineWidth: 1,
};

export const Platform = {
  OS: "ios" as const,
  select: <T>(spec: { ios?: T; default?: T }) => spec.ios ?? spec.default,
};

let colorScheme: "light" | "dark" | null = "light";
/** Test control: the system appearance `useColorScheme` reports. */
export const __setColorScheme = (scheme: "light" | "dark" | null) => {
  colorScheme = scheme;
};
export const useColorScheme = () => colorScheme;
export const useWindowDimensions = () => ({
  width: 390,
  height: 844,
  scale: 3,
  fontScale: 1,
});

/** Messages passed to `announceForAccessibility`, in order. */
export const __announcements: string[] = [];
export const AccessibilityInfo = {
  announceForAccessibility: (message: string) => {
    __announcements.push(message);
  },
};

export default {
  View,
  Text,
  TouchableOpacity,
  TextInput,
  StyleSheet,
  Pressable,
  ScrollView,
  FlatList,
  RefreshControl,
  Modal,
  Platform,
  Keyboard,
  KeyboardAvoidingView,
};
