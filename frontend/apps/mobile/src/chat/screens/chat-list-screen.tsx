import React, { useCallback, useMemo, useState } from "react";
import { RefreshControl, TextInput, View } from "react-native";
import { FlashList } from "@shopify/flash-list";
import {
  Banner,
  EmptyState,
  ErrorState,
  Icon,
  Skeleton,
  Text,
  useTheme,
} from "@notrelix/ui-mobile";
import { ChatListRowItem } from "../components/list-row";
import { copy } from "../copy";
import { useChatList } from "../data/use-chat-list";
import { useChatConnection } from "../host/use-chat-realtime";
import type { ChatListRow } from "../model/list-model";
import { clockText } from "../model/time";

export interface ChatListScreenProps {
  readonly onOpen: (row: Pick<ChatListRow, "id" | "kind">) => void;
  /** Shown above the title (the app's root header). */
  readonly header?: React.ReactNode;
}

type Entry =
  | {
      readonly kind: "section";
      readonly key: string;
      readonly title: string;
      readonly count: number;
    }
  | { readonly kind: "row"; readonly key: string; readonly row: ChatListRow };

function entriesOf(
  sections: ReturnType<typeof useChatList>["sections"],
): Entry[] {
  const parts: Array<[string, string, readonly ChatListRow[]]> = [
    ["unread", copy.sections.unread, sections.unread],
    ["channels", copy.sections.channels, sections.channels],
    ["direct", copy.sections.direct, sections.direct],
  ];
  return parts.flatMap(([key, title, rows]) =>
    rows.length === 0
      ? []
      : [
          {
            kind: "section" as const,
            key: `s-${key}`,
            title,
            count: rows.length,
          },
          ...rows.map((row) => ({
            kind: "row" as const,
            key: `r-${row.id}`,
            row,
          })),
        ],
  );
}

function ListSkeleton(): React.ReactNode {
  const theme = useTheme();
  return (
    <View
      accessibilityLabel={copy.common.loading}
      accessibilityRole="progressbar"
      style={{ padding: theme.spacing[4], gap: theme.spacing[5] }}
    >
      {Array.from({ length: 6 }, (_, i) => (
        <View key={i} style={{ flexDirection: "row", gap: theme.spacing[3] }}>
          <Skeleton width={48} height={48} radius={theme.radius.xl} />
          <View
            style={{ flex: 1, gap: theme.spacing[2], justifyContent: "center" }}
          >
            <Skeleton width="55%" height={16} />
            <Skeleton width="80%" height={12} />
          </View>
        </View>
      ))}
    </View>
  );
}

/** The Chat tab: unread first, then channels and direct messages, with a search over names. */
export function ChatListScreen({
  onOpen,
  header,
}: ChatListScreenProps): React.ReactNode {
  const theme = useTheme();
  const [query, setQuery] = useState("");
  const list = useChatList(query);
  const connection = useChatConnection();
  const entries = useMemo(() => entriesOf(list.sections), [list.sections]);
  const refresh = useCallback(() => list.refetch(), [list]);
  const searching = query.trim().length > 0;

  let body: React.ReactNode;
  if (list.loading) body = <ListSkeleton />;
  else if (list.failed)
    body = (
      <ErrorState
        title={copy.common.errorTitle}
        description={copy.common.errorHint}
        onRetry={refresh}
        retryLabel={copy.common.retry}
      />
    );
  else if (list.empty)
    body = (
      <EmptyState
        title={copy.list.emptyTitle}
        description={copy.list.emptyHint}
      />
    );
  else if (entries.length === 0 && searching)
    body = (
      <EmptyState
        title={copy.list.noMatchTitle}
        description={copy.list.noMatchHint}
        action={{ label: copy.list.clearSearch, onPress: () => setQuery("") }}
      />
    );
  else
    body = (
      <FlashList
        data={entries}
        keyExtractor={(entry) => entry.key}
        getItemType={(entry) => entry.kind}
        keyboardShouldPersistTaps="handled"
        renderItem={({ item: entry }) =>
          entry.kind === "section" ? (
            <View
              accessible
              accessibilityRole="header"
              accessibilityLabel={`${entry.title}, ${entry.count}`}
              style={{
                flexDirection: "row",
                gap: theme.spacing[2],
                paddingHorizontal: theme.spacing[4],
                paddingTop: theme.spacing[4],
                paddingBottom: theme.spacing[2],
              }}
            >
              <Text variant="label" tone="muted" accessibilityRole="none">
                {entry.title}
              </Text>
              <Text variant="label" tone="muted" accessibilityRole="none">
                {entry.count}
              </Text>
            </View>
          ) : (
            <ChatListRowItem row={entry.row} onPress={onOpen} />
          )
        }
        refreshControl={
          <RefreshControl refreshing={list.refreshing} onRefresh={refresh} />
        }
        contentContainerStyle={{ paddingBottom: theme.spacing[8] }}
      />
    );

  return (
    <View style={{ flex: 1, backgroundColor: theme.colors.canvas }}>
      {header}
      <View
        style={{
          paddingHorizontal: theme.spacing[4],
          paddingTop: theme.spacing[2],
        }}
      >
        <Text variant="page-title">{copy.title}</Text>
      </View>
      <View
        style={{
          margin: theme.spacing[4],
          minHeight: theme.sizes.touchTarget,
          flexDirection: "row",
          alignItems: "center",
          gap: theme.spacing[2],
          paddingHorizontal: theme.spacing[3],
          borderRadius: theme.radius.xl,
          backgroundColor: theme.colors.subtle,
        }}
      >
        <Icon name="Search" size={18} tone="muted" />
        <TextInput
          accessibilityLabel={copy.searchLabel}
          placeholder={copy.searchPlaceholder}
          placeholderTextColor={theme.colors.textMeta}
          value={query}
          onChangeText={setQuery}
          returnKeyType="search"
          autoCorrect={false}
          style={{
            flex: 1,
            color: theme.colors.text,
            fontFamily: theme.text.body.fontFamily,
            fontSize: 16,
            paddingVertical: theme.spacing[2],
          }}
        />
      </View>
      {list.offline || connection === "reconnecting" ? (
        <Banner
          tone="offline"
          message={
            list.updatedAt > 0
              ? `${copy.common.offline} · ${copy.common.staleSince(clockText(new Date(list.updatedAt).toISOString()))}`
              : copy.common.offline
          }
        />
      ) : null}
      {body}
    </View>
  );
}
