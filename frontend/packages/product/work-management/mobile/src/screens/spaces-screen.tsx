import React, { useMemo, useState } from "react";
import { Pressable, RefreshControl, ScrollView, View } from "react-native";
import {
  Avatar,
  Banner,
  EmptyState,
  ErrorState,
  Icon,
  Text,
  TextField,
  useTheme,
} from "@notrelix/ui-mobile";
import { RowsSkeleton, SectionLabel, clockText } from "../components/states";
import { copy } from "../copy";
import { useBoardEntries } from "../data/feed-queries";
import { useSpaceTree } from "../data/use-spaces";
import {
  buildSpaceRows,
  countSpaces,
  type SpaceRow,
} from "../model/spaces-model";
import { isOffline } from "../model/row-writes";

export interface SpacesScreenProps {
  readonly onOpenBoard: (boardId: string) => void;
  readonly header?: React.ReactNode;
}

function SpaceItem({
  row,
  depth,
  searching,
  onOpenBoard,
}: {
  readonly row: SpaceRow;
  readonly depth: number;
  readonly searching: boolean;
  readonly onOpenBoard: (boardId: string) => void;
}): React.ReactNode {
  const theme = useTheme();
  const [open, setOpen] = useState(false);
  const expanded = open || searching;
  const expandable = row.boards.length + row.children.length > 0;
  return (
    <View>
      <Pressable
        accessibilityRole="button"
        accessibilityLabel={`${row.name}, ${row.subtitle}`}
        accessibilityState={{ expanded: expandable ? expanded : undefined }}
        accessibilityHint={expanded ? copy.spaces.collapse : copy.spaces.expand}
        disabled={!expandable}
        onPress={() => setOpen(!open)}
        style={({ pressed }) => ({
          minHeight: 64,
          flexDirection: "row",
          alignItems: "center",
          gap: theme.spacing[3],
          paddingLeft: theme.spacing[4] + depth * theme.spacing[5],
          paddingRight: theme.spacing[4],
          backgroundColor: pressed ? theme.colors.hover : "transparent",
        })}
      >
        <Avatar name={row.name} size={40} />
        <View style={{ flex: 1, gap: 2 }}>
          <Text variant="subheading" numberOfLines={1}>
            {row.name}
          </Text>
          <Text variant="metadata" tone="meta" numberOfLines={1}>
            {row.subtitle}
          </Text>
        </View>
        {expandable ? (
          <Icon
            name={expanded ? "ChevronDown" : "ChevronRight"}
            size={18}
            tone="meta"
          />
        ) : null}
      </Pressable>
      {expanded ? (
        <View>
          {row.boards.map((board) => (
            <Pressable
              key={board.id}
              accessibilityRole="button"
              accessibilityLabel={`${copy.spaces.boardKind} ${board.title}`}
              onPress={() => onOpenBoard(board.id)}
              style={({ pressed }) => ({
                minHeight: 52,
                justifyContent: "center",
                paddingLeft:
                  theme.spacing[4] +
                  (depth + 1) * theme.spacing[5] +
                  40 -
                  theme.spacing[5],
                paddingRight: theme.spacing[4],
                backgroundColor: pressed ? theme.colors.hover : "transparent",
              })}
            >
              <Text variant="body" numberOfLines={1}>
                {board.title}
              </Text>
              <Text variant="metadata" tone="meta">
                {copy.spaces.boardKind}
              </Text>
            </Pressable>
          ))}
          {row.children.map((child) => (
            <SpaceItem
              key={child.id}
              row={child}
              depth={depth + 1}
              searching={searching}
              onOpenBoard={onOpenBoard}
            />
          ))}
        </View>
      ) : null}
    </View>
  );
}

/** "Space": the Spaces and Boards the member can open, searchable. */
export function SpacesScreen({
  onOpenBoard,
  header,
}: SpacesScreenProps): React.ReactNode {
  const theme = useTheme();
  const tree = useSpaceTree();
  const boards = useBoardEntries();
  const [query, setQuery] = useState("");
  const rows = useMemo(
    () => buildSpaceRows(tree.data ?? [], boards.data ?? [], query),
    [tree.data, boards.data, query],
  );
  const refresh = () => {
    void tree.refetch();
    void boards.refetch();
  };
  const offline =
    tree.isError && isOffline(tree.error) && tree.data !== undefined;

  let body: React.ReactNode;
  if (tree.isPending) body = <RowsSkeleton />;
  else if (tree.isError && tree.data === undefined)
    body = (
      <ErrorState
        title={copy.common.errorTitle}
        description={copy.common.errorHint}
        onRetry={refresh}
        retryLabel={copy.common.retry}
      />
    );
  else if (rows.length === 0)
    body = (
      <EmptyState
        title={query ? copy.spaces.noMatch : copy.spaces.emptyTitle}
        description={query ? undefined : copy.spaces.emptyHint}
      />
    );
  else
    body = (
      <>
        <SectionLabel title={copy.spaces.title} count={countSpaces(rows)} />
        {rows.map((row) => (
          <SpaceItem
            key={row.id}
            row={row}
            depth={0}
            searching={query.trim().length > 0}
            onOpenBoard={onOpenBoard}
          />
        ))}
      </>
    );

  return (
    <View style={{ flex: 1, backgroundColor: theme.colors.canvas }}>
      {header}
      {offline ? (
        <Banner
          tone="offline"
          message={`${copy.common.offlineBanner} · ${copy.common.staleSince(clockText(tree.dataUpdatedAt))}`}
        />
      ) : null}
      <ScrollView
        keyboardShouldPersistTaps="handled"
        refreshControl={
          <RefreshControl refreshing={tree.isRefetching} onRefresh={refresh} />
        }
      >
        <View
          style={{
            paddingHorizontal: theme.spacing[4],
            paddingTop: theme.spacing[2],
            gap: theme.spacing[3],
          }}
        >
          <Text variant="page-title">{copy.spaces.title}</Text>
          <TextField
            label={copy.spaces.search}
            placeholder={copy.spaces.search}
            value={query}
            onChangeText={setQuery}
            returnKeyType="search"
          />
        </View>
        {body}
      </ScrollView>
    </View>
  );
}
