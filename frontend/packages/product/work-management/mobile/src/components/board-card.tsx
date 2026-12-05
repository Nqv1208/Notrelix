import React from "react";
import { Pressable, View, type ViewProps } from "react-native";
import {
  Avatar,
  Icon,
  SwipeableRow,
  Text,
  accessibilityActionsFor,
  useTheme,
} from "@notrelix/ui-mobile";
import { copy } from "../copy";
import type { CardWrite } from "../data/use-board-writes";
import { cardActionSet, type CardHandlers } from "../model/board-actions";
import type { BoardCapability, BoardCardView } from "../model/board-model";
import { PriorityBars, StatusGlyph } from "./glyphs";
import { CardMenu } from "./card-menu";

export interface BoardCardProps {
  readonly card: BoardCardView;
  readonly handlers: CardHandlers;
  readonly capability: BoardCapability;
  readonly canFinish: boolean;
  readonly write?: CardWrite;
  readonly onRetry: (card: BoardCardView) => void;
  readonly onReload: (card: BoardCardView) => void;
}

function Caption({
  card,
  write,
  onRetry,
  onReload,
}: Pick<BoardCardProps, "card" | "write" | "onRetry" | "onReload">) {
  const theme = useTheme();
  if (!write) return null;
  const label =
    write.status === "pending"
      ? copy.write.pending
      : write.status === "conflict"
        ? copy.write.conflict
        : copy.write.failed;
  const action =
    write.status === "conflict" ? copy.actions.reload : copy.actions.retry;
  return (
    <View
      style={{
        flexDirection: "row",
        alignItems: "center",
        justifyContent: "space-between",
        paddingTop: theme.spacing[2],
      }}
    >
      <Text
        variant="metadata"
        tone={write.status === "pending" ? "meta" : "danger"}
      >
        {label}
      </Text>
      {write.status !== "pending" ? (
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={action}
          hitSlop={{ top: 12, bottom: 12, left: 12, right: 12 }}
          onPress={() =>
            write.status === "conflict" ? onReload(card) : onRetry(card)
          }
        >
          <Text variant="label" tone="accent">
            {action}
          </Text>
        </Pressable>
      ) : null}
    </View>
  );
}

function label(card: BoardCardView): string {
  return [card.title, card.key, card.due.text].filter(Boolean).join(", ");
}

/** A Kanban card (Board-Kanban): key and status, title, then due, checklist, comments and the person. */
export function KanbanCard(props: BoardCardProps): React.ReactNode {
  const { card, handlers, capability, canFinish, write } = props;
  const theme = useTheme();
  const set = cardActionSet(
    card,
    handlers,
    capability,
    canFinish,
    write?.status === "pending",
  );
  const first = card.assignees[0];
  return (
    <CardMenu card={card} actions={set.menu} lifted={<CardFace card={card} />}>
      {(open, a11y) => (
        <View
          style={{
            marginHorizontal: theme.spacing[4],
            marginBottom: theme.spacing[3],
          }}
        >
          <Pressable
            {...a11y}
            accessibilityRole="button"
            accessibilityLabel={label(card)}
            onPress={() => handlers.onOpen(card)}
            onLongPress={open}
            style={({ pressed }) => ({
              padding: theme.spacing[3] + 2,
              borderRadius: theme.radius.lg,
              borderWidth: theme.borderWidth.control,
              borderColor: theme.colors.line,
              backgroundColor: pressed
                ? theme.colors.hover
                : theme.colors.panel,
              opacity: write?.status === "pending" ? 0.6 : 1,
            })}
          >
            <CardFace card={card} first={first?.name} />
          </Pressable>
          <Caption
            card={card}
            write={write}
            onRetry={props.onRetry}
            onReload={props.onReload}
          />
        </View>
      )}
    </CardMenu>
  );
}

/** The inside of a Kanban card; also what the long-press menu lifts above the scrim. */
export function CardFace({
  card,
  first,
}: {
  readonly card: BoardCardView;
  readonly first?: string;
}): React.ReactNode {
  const theme = useTheme();
  const who = first ?? card.assignees[0]?.name;
  return (
    <View>
      <View
        style={{
          flexDirection: "row",
          alignItems: "center",
          justifyContent: "space-between",
        }}
      >
        <Text variant="key" tone="meta">
          {card.key ?? ""}
        </Text>
        <StatusGlyph bucket={card.bucket} size={18} />
      </View>
      <Text
        variant="card-title"
        numberOfLines={2}
        style={{ marginTop: theme.spacing[1], marginBottom: theme.spacing[3] }}
      >
        {card.title}
      </Text>
      <View
        style={{
          flexDirection: "row",
          alignItems: "center",
          gap: theme.spacing[3],
        }}
      >
        {card.due.text ? (
          <View style={{ flexDirection: "row", gap: 4, alignItems: "center" }}>
            <Icon
              name="Calendar"
              size={14}
              tone={card.overdue ? "danger" : "meta"}
            />
            <Text variant="metadata" tone={card.overdue ? "danger" : "muted"}>
              {card.due.text}
            </Text>
          </View>
        ) : null}
        {card.checklist ? (
          <View style={{ flexDirection: "row", gap: 4, alignItems: "center" }}>
            <Icon name="Check" size={14} tone="meta" />
            <Text variant="metadata" tone="muted">
              {copy.board.checklist(card.checklist.done, card.checklist.total)}
            </Text>
          </View>
        ) : null}
        {card.comments > 0 ? (
          <View
            accessible
            accessibilityLabel={copy.board.comments(card.comments)}
            style={{ flexDirection: "row", gap: 4, alignItems: "center" }}
          >
            <Icon name="MessageSquare" size={14} tone="meta" />
            <Text variant="metadata" tone="muted">
              {card.comments}
            </Text>
          </View>
        ) : null}
        <View style={{ flex: 1 }} />
        {who ? <Avatar name={who} size={24} /> : null}
      </View>
    </View>
  );
}

type Rotor = ReturnType<typeof accessibilityActionsFor>;

/**
 * The row the swipe wraps. The swipe puts its own screen-reader actions on its
 * child; this merges the long-press menu's in, so a screen-reader user reaches
 * every action the menu has, with or without a swipe.
 */
function RowShell({
  extra,
  accessibilityActions = [],
  onAccessibilityAction,
  ...rest
}: ViewProps & {
  readonly extra: Rotor;
  readonly accessibilityActions?: readonly { name: string; label?: string }[];
  readonly onAccessibilityAction?: Rotor["onAccessibilityAction"];
}): React.ReactNode {
  const own = new Set(accessibilityActions.map((a) => a.name));
  return (
    <View
      {...rest}
      accessible
      accessibilityRole="button"
      accessibilityActions={[
        ...accessibilityActions,
        ...extra.accessibilityActions.filter((a) => !own.has(a.name)),
      ]}
      onAccessibilityAction={(event) =>
        own.has(event.nativeEvent.actionName)
          ? onAccessibilityAction?.(event)
          : extra.onAccessibilityAction(event)
      }
    />
  );
}

/** A row of the list view (Board-List): status ring that opens the status picker, title, key and due, person. */
export function BoardListRow(
  props: BoardCardProps & {
    readonly onChangeStatus: (card: BoardCardView) => void;
    readonly raised?: boolean;
  },
): React.ReactNode {
  const { card, handlers, capability, canFinish, write } = props;
  const theme = useTheme();
  const set = cardActionSet(
    card,
    handlers,
    capability,
    canFinish,
    write?.status === "pending",
  );
  const edit = capability === "edit" || capability === "manage";
  const first = card.assignees[0];
  const subtitle = [card.key, card.due.text].filter(Boolean).join(" · ");
  const background = theme.colors.canvas;
  return (
    <CardMenu card={card} actions={set.menu} lifted={<CardFace card={card} />}>
      {(open, a11y) => (
        <View>
          <SwipeableRow startActions={set.start} endActions={set.end}>
            <RowShell
              extra={a11y}
              accessibilityLabel={label(card)}
              style={{
                minHeight: 68,
                flexDirection: "row",
                alignItems: "center",
                paddingHorizontal: theme.spacing[4],
                gap: theme.spacing[3],
                backgroundColor: background,
                opacity: write?.status === "pending" ? 0.6 : 1,
              }}
            >
              <Pressable
                accessibilityRole="button"
                accessibilityLabel={copy.board.changeStatus(
                  card.key ?? card.title,
                )}
                disabled={!edit}
                hitSlop={8}
                onPress={() => props.onChangeStatus(card)}
                style={{
                  width: theme.sizes.touchTarget,
                  height: theme.sizes.touchTarget,
                  marginLeft: -theme.spacing[3],
                  marginRight: -theme.spacing[2],
                  alignItems: "center",
                  justifyContent: "center",
                }}
              >
                <StatusGlyph bucket={card.bucket} />
              </Pressable>
              <Pressable
                accessibilityRole="button"
                accessibilityLabel={label(card)}
                onPress={() => handlers.onOpen(card)}
                onLongPress={open}
                style={{ flex: 1, paddingVertical: theme.spacing[3], gap: 2 }}
              >
                <Text variant="subheading" numberOfLines={2}>
                  {card.title}
                </Text>
                {subtitle ? (
                  <Text
                    variant="metadata"
                    tone={card.overdue ? "danger" : "meta"}
                    numberOfLines={1}
                  >
                    {subtitle}
                  </Text>
                ) : null}
              </Pressable>
              <View style={{ alignItems: "flex-end", gap: theme.spacing[1] }}>
                {first ? <Avatar name={first.name} size={24} /> : null}
                {card.priority ? (
                  <PriorityBars priority={card.priority} />
                ) : null}
              </View>
            </RowShell>
          </SwipeableRow>
          <View
            style={{
              paddingHorizontal: theme.spacing[4],
              backgroundColor: background,
            }}
          >
            <Caption
              card={card}
              write={write}
              onRetry={props.onRetry}
              onReload={props.onReload}
            />
          </View>
        </View>
      )}
    </CardMenu>
  );
}
