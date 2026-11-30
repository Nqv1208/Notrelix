import React from "react";
import { Pressable, View } from "react-native";
import { ContextMenu, SwipeableRow, Text, useTheme } from "@notrelix/ui-mobile";
import { copy } from "../copy";
import type { WorkRow } from "../model/my-work-model";
import { rowActionSet, type RowActionHandlers } from "../model/row-actions";
import { writeCaption, type WriteState } from "../model/row-writes";
import { PriorityBars, StatusGlyph } from "./glyphs";

export interface WorkRowItemProps {
  readonly row: WorkRow;
  readonly handlers: RowActionHandlers;
  readonly write?: WriteState;
  /** Retry after a failure. */
  readonly onRetry: (row: WorkRow) => void;
  /** "Tải lại" after a conflict. */
  readonly onReload: (row: WorkRow) => void;
  /** Row sits on a card (Home) instead of the page. */
  readonly raised?: boolean;
}

/** One task: swipe right Xong, left Hoãn / Đổi hạn; the same actions in the long-press menu. */
export function WorkRowItem({
  row,
  handlers,
  write,
  onRetry,
  onReload,
  raised = false,
}: WorkRowItemProps): React.ReactNode {
  const theme = useTheme();
  const set = rowActionSet(row, handlers, write?.status === "pending");
  const caption = writeCaption(write);
  const subtitle = [row.key, row.boardName].filter(Boolean).join(" · ");
  return (
    <ContextMenu title={copy.myWork.rowMore(row.title)} actions={set.menu}>
      {(open, a11y) => (
        <View>
          <SwipeableRow startActions={set.start} endActions={set.end}>
            <Pressable
              {...a11y}
              accessibilityRole="button"
              accessibilityLabel={[row.title, subtitle, row.due.text]
                .filter(Boolean)
                .join(", ")}
              onPress={() => handlers.onOpen(row)}
              onLongPress={open}
              style={({ pressed }) => ({
                minHeight: 64,
                flexDirection: "row",
                alignItems: "center",
                gap: theme.spacing[3],
                paddingHorizontal: theme.spacing[4],
                paddingVertical: theme.spacing[3],
                // Opaque, so the swipe actions behind it only show as the row moves.
                backgroundColor: pressed
                  ? theme.colors.hover
                  : raised
                    ? theme.colors.raised
                    : theme.colors.canvas,
                opacity: write?.status === "pending" ? 0.6 : 1,
              })}
            >
              <StatusGlyph bucket={row.bucket} />
              <View style={{ flex: 1, gap: 2 }}>
                <Text variant="subheading" numberOfLines={2}>
                  {row.title}
                </Text>
                {subtitle ? (
                  <Text variant="metadata" tone="meta" numberOfLines={1}>
                    {subtitle}
                  </Text>
                ) : null}
              </View>
              <View style={{ alignItems: "flex-end", gap: theme.spacing[1] }}>
                {row.due.text ? (
                  <Text
                    variant="metadata"
                    tone={row.due.tone === "danger" ? "danger" : "muted"}
                  >
                    {row.due.text}
                  </Text>
                ) : null}
                {row.priority ? <PriorityBars priority={row.priority} /> : null}
              </View>
            </Pressable>
          </SwipeableRow>
          {caption && write ? (
            <View
              style={{
                flexDirection: "row",
                alignItems: "center",
                justifyContent: "space-between",
                paddingHorizontal: theme.spacing[4],
                paddingBottom: theme.spacing[2],
                backgroundColor: raised
                  ? theme.colors.raised
                  : theme.colors.canvas,
              }}
            >
              <Text
                variant="metadata"
                tone={write.status === "pending" ? "meta" : "danger"}
              >
                {caption}
              </Text>
              {write.status !== "pending" ? (
                <Pressable
                  accessibilityRole="button"
                  accessibilityLabel={
                    write.status === "conflict"
                      ? copy.actions.reload
                      : copy.actions.retry
                  }
                  hitSlop={{ top: 12, bottom: 12, left: 12, right: 12 }}
                  onPress={() =>
                    write.status === "conflict" ? onReload(row) : onRetry(row)
                  }
                >
                  <Text variant="label" tone="accent">
                    {write.status === "conflict"
                      ? copy.actions.reload
                      : copy.actions.retry}
                  </Text>
                </Pressable>
              ) : null}
            </View>
          ) : null}
        </View>
      )}
    </ContextMenu>
  );
}
