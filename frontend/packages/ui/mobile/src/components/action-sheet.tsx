import React, { type ReactElement } from "react";
import { Pressable, View } from "react-native";
import type { IconName } from "../icons/icon-set";
import { useTheme } from "../theme/theme-provider";
import { hapticMenu } from "./haptics";
import { Icon } from "./icon";
import { Sheet } from "./sheet";
import { Text } from "./text";

export interface MenuAction {
  readonly key: string;
  readonly label: string;
  readonly icon?: IconName;
  readonly destructive?: boolean;
  readonly disabled?: boolean;
  readonly onPress: () => void;
}

/**
 * `accessibilityActions` + handler for a row, so every menu or swipe action
 * is reachable with a screen reader's actions rotor (not only by gesture).
 */
export function accessibilityActionsFor(
  actions: readonly Pick<
    MenuAction,
    "key" | "label" | "onPress" | "disabled"
  >[],
): {
  readonly accessibilityActions: readonly { name: string; label: string }[];
  readonly onAccessibilityAction: (event: {
    nativeEvent: { actionName: string };
  }) => void;
} {
  const enabled = actions.filter((action) => !action.disabled);
  return {
    accessibilityActions: enabled.map((a) => ({ name: a.key, label: a.label })),
    onAccessibilityAction: (event) => {
      enabled.find((a) => a.key === event.nativeEvent.actionName)?.onPress();
    },
  };
}

export interface ActionSheetProps {
  readonly visible: boolean;
  readonly onClose: () => void;
  readonly title?: string;
  readonly actions: readonly MenuAction[];
  readonly cancelLabel?: string;
}

export function ActionSheet({
  visible,
  onClose,
  title,
  actions,
  cancelLabel = "Huỷ",
}: ActionSheetProps): React.ReactNode {
  const theme = useTheme();
  const row = (
    action: MenuAction,
    onPress: () => void,
    tone: "default" | "danger",
  ) => (
    <Pressable
      key={action.key}
      accessibilityRole="button"
      accessibilityLabel={action.label}
      accessibilityState={{ disabled: action.disabled }}
      disabled={action.disabled}
      onPress={onPress}
      style={({ pressed }) => ({
        minHeight: theme.sizes.touchTarget + 4,
        flexDirection: "row",
        alignItems: "center",
        gap: theme.spacing[3],
        paddingHorizontal: theme.spacing[4],
        backgroundColor: pressed ? theme.colors.hover : "transparent",
        opacity: action.disabled ? 0.5 : 1,
      })}
    >
      {action.icon ? <Icon name={action.icon} size={20} tone={tone} /> : null}
      <Text variant="subheading" tone={tone}>
        {action.label}
      </Text>
    </Pressable>
  );
  return (
    <Sheet
      visible={visible}
      onClose={onClose}
      title={title}
      closeLabel={cancelLabel}
    >
      <View>
        {actions.map((action) =>
          row(
            action,
            () => {
              onClose();
              action.onPress();
            },
            action.destructive ? "danger" : "default",
          ),
        )}
        {row(
          { key: "cancel", label: cancelLabel, onPress: onClose },
          onClose,
          "default",
        )}
      </View>
    </Sheet>
  );
}

export interface ContextMenuProps {
  readonly title?: string;
  readonly actions: readonly MenuAction[];
  /** Receives `open` (wire it to a row's `onLongPress`) and the rotor props. */
  readonly children: (
    open: () => void,
    accessibility: ReturnType<typeof accessibilityActionsFor>,
  ) => ReactElement;
}

/** Long-press menu: the same actions as an `ActionSheet`, opened by the row. */
export function ContextMenu({
  title,
  actions,
  children,
}: ContextMenuProps): React.ReactNode {
  const [visible, setVisible] = React.useState(false);
  const open = () => {
    hapticMenu();
    setVisible(true);
  };
  return (
    <>
      {children(open, accessibilityActionsFor(actions))}
      <ActionSheet
        visible={visible}
        onClose={() => setVisible(false)}
        title={title}
        actions={actions}
      />
    </>
  );
}
