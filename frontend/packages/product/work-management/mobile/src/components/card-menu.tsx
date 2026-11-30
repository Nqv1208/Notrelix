import React, { useState, type ReactElement, type ReactNode } from "react";
import { Modal, Pressable, StyleSheet, View } from "react-native";
import {
  Icon,
  Text,
  accessibilityActionsFor,
  hapticMenu,
  hapticSelection,
  useToast,
  useTheme,
  type MenuAction,
} from "@notrelix/ui-mobile";
import { useItemFollowing } from "@notrelix/work-management-state";
import { copy } from "../copy";
import { useWorkHost } from "../host/work-host";
import type { BoardCardView } from "../model/board-model";

export interface CardMenuProps {
  readonly card: BoardCardView;
  readonly actions: readonly MenuAction[];
  /** The card as it is lifted above the scrim (Board-ContextMenu). */
  readonly lifted: ReactNode;
  /** Receives `open` (wire it to `onLongPress`) and the screen-reader actions. */
  readonly children: (
    open: () => void,
    accessibility: ReturnType<typeof accessibilityActionsFor>,
  ) => ReactElement;
}

/** "Theo dõi" says what it will do: it reads whether the member follows the item once the menu is open. */
function useFollowAction(
  card: BoardCardView,
  close: () => void,
): (action: MenuAction) => MenuAction {
  const { workspaceId } = useWorkHost();
  const follow = useItemFollowing(card.id, workspaceId);
  const toast = useToast();
  return (action) => {
    if (action.key !== "follow") return action;
    const following = follow.following === true;
    return {
      ...action,
      label: following ? copy.board.menu.unfollow : copy.board.menu.follow,
      disabled: follow.following === null,
      // The menu stays until the write answers: the answer is told by a toast from the hook the menu holds.
      onPress: () =>
        follow.setFollowing(!following, {
          onSuccess: () => {
            toast.show({
              message: following ? copy.board.unfollowed : copy.board.followed,
              tone: "success",
            });
            close();
          },
          onError: () => {
            toast.show({ message: copy.board.followFailed, tone: "danger" });
            close();
          },
        }),
    };
  };
}

function MenuBody({
  card,
  actions,
  lifted,
  onClose,
}: Omit<CardMenuProps, "children"> & {
  readonly onClose: () => void;
}): React.ReactNode {
  const theme = useTheme();
  const withFollow = useFollowAction(card, onClose);
  return (
    <View
      style={{ flex: 1, justifyContent: "center", padding: theme.spacing[4] }}
    >
      <Pressable
        accessibilityRole="button"
        accessibilityLabel={copy.quickAdd.close}
        onPress={onClose}
        style={[
          StyleSheet.absoluteFill,
          { backgroundColor: theme.colors.scrim },
        ]}
      />
      <View accessibilityViewIsModal style={{ gap: theme.spacing[3] }}>
        <View
          style={{
            transform: [{ scale: 1.03 }],
            padding: theme.spacing[3] + 2,
            borderRadius: theme.radius.lg,
            backgroundColor: theme.colors.panel,
            borderWidth: theme.borderWidth.control,
            borderColor: theme.colors.line,
          }}
        >
          {lifted}
        </View>
        <View
          accessibilityRole="menu"
          style={{
            alignSelf: "flex-start",
            width: 268,
            borderRadius: theme.radius.lg,
            backgroundColor: theme.colors.raised,
            overflow: "hidden",
          }}
        >
          {actions.map((raw) => {
            const action = withFollow(raw);
            return (
              <Pressable
                key={action.key}
                accessibilityRole="menuitem"
                accessibilityLabel={action.label}
                accessibilityState={{ disabled: action.disabled }}
                disabled={action.disabled}
                onPress={() => {
                  hapticSelection();
                  if (action.key !== "follow") onClose();
                  action.onPress();
                }}
                style={({ pressed }) => ({
                  minHeight: 46,
                  flexDirection: "row",
                  alignItems: "center",
                  justifyContent: "space-between",
                  gap: theme.spacing[3],
                  paddingHorizontal: theme.spacing[4],
                  backgroundColor: pressed ? theme.colors.hover : "transparent",
                  opacity: action.disabled ? 0.5 : 1,
                })}
              >
                <Text
                  variant="body"
                  tone={action.destructive ? "danger" : "default"}
                >
                  {action.label}
                </Text>
                {action.icon ? (
                  <Icon name={action.icon} size={18} tone="muted" />
                ) : null}
              </Pressable>
            );
          })}
        </View>
      </View>
    </View>
  );
}

/** Long-press menu of a board card: the card lifted above a scrim with its actions beneath. */
export function CardMenu({
  card,
  actions,
  lifted,
  children,
}: CardMenuProps): React.ReactNode {
  const [visible, setVisible] = useState(false);
  const open = () => {
    hapticMenu();
    setVisible(true);
  };
  return (
    <>
      {children(
        open,
        accessibilityActionsFor(actions.filter((a) => a.key !== "follow")),
      )}
      {visible ? (
        <Modal
          visible
          transparent
          animationType="fade"
          onRequestClose={() => setVisible(false)}
          statusBarTranslucent
        >
          <MenuBody
            card={card}
            actions={actions}
            lifted={lifted}
            onClose={() => setVisible(false)}
          />
        </Modal>
      ) : null}
    </>
  );
}
