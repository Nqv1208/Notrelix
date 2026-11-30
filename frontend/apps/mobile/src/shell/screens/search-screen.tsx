import React, { useEffect, useState } from "react";
import { Pressable, ScrollView, TextInput, View } from "react-native";
import {
  Chip,
  EmptyState,
  ErrorState,
  Icon,
  IconButton,
  Skeleton,
  Text,
  useTheme,
} from "@notrelix/ui-mobile";
import type { SearchHit, SearchResults } from "../shell-api";
import {
  SEARCH_FILTERS,
  SECTION_TITLES,
  highlightParts,
  isEmptyResult,
  resultCounts,
  sectionsFor,
  type SearchFilter,
} from "../search-model";
import { ShellIcon } from "../shell-icon";

export type SearchState =
  | { readonly kind: "idle" }
  | { readonly kind: "loading" }
  | { readonly kind: "error" }
  | { readonly kind: "results"; readonly results: SearchResults };

export interface SearchViewProps {
  readonly text: string;
  readonly onChangeText: (text: string) => void;
  readonly onSubmit: () => void;
  readonly onCancel: () => void;
  readonly state: SearchState;
  readonly recent: readonly string[];
  readonly onPickRecent: (query: string) => void;
  readonly onClearRecent: () => void;
  readonly onOpen: (hit: SearchHit) => void;
  readonly onRetry: () => void;
  readonly topInset?: number;
}

function Marked({ text, query }: { text: string; query: string }) {
  const theme = useTheme();
  return (
    <Text variant="subheading" numberOfLines={2}>
      {highlightParts(text, query).map((part, i) =>
        part.match ? (
          <Text
            key={i}
            variant="subheading"
            style={{ backgroundColor: theme.colors.warningSoft }}
          >
            {part.text}
          </Text>
        ) : (
          part.text
        ),
      )}
    </Text>
  );
}

function HitRow({
  hit,
  query,
  onOpen,
}: {
  hit: SearchHit;
  query: string;
  onOpen: () => void;
}) {
  const theme = useTheme();
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={
        hit.subtitle ? `${hit.title}, ${hit.subtitle}` : hit.title
      }
      onPress={onOpen}
      style={({ pressed }) => ({
        minHeight: 56,
        justifyContent: "center",
        paddingHorizontal: theme.spacing[4],
        paddingVertical: theme.spacing[2],
        backgroundColor: pressed ? theme.colors.hover : "transparent",
      })}
    >
      <Marked text={hit.title} query={query} />
      {hit.subtitle ? (
        <Text variant="metadata" tone="meta" numberOfLines={1}>
          {hit.subtitle}
        </Text>
      ) : null}
    </Pressable>
  );
}

/** The search screen: the field and filters on top, recent searches when idle, sections of results otherwise. */
export function SearchView(props: SearchViewProps): React.ReactNode {
  const theme = useTheme();
  const [filter, setFilter] = useState<SearchFilter>("all");
  const { state, text } = props;
  const results = state.kind === "results" ? state.results : null;
  const counts = results ? resultCounts(results) : null;

  return (
    <View
      style={{
        flex: 1,
        backgroundColor: theme.colors.canvas,
        paddingTop: props.topInset ?? 0,
      }}
    >
      <View
        style={{
          flexDirection: "row",
          alignItems: "center",
          gap: theme.spacing[2],
          padding: theme.spacing[4],
        }}
      >
        <View
          style={{
            flex: 1,
            minHeight: theme.sizes.touchTarget,
            flexDirection: "row",
            alignItems: "center",
            gap: theme.spacing[2],
            paddingLeft: theme.spacing[3],
            borderRadius: theme.radius.lg,
            backgroundColor: theme.colors.subtle,
          }}
        >
          <Icon name="Search" size={18} tone="muted" />
          <TextInput
            accessibilityLabel="Tìm kiếm"
            placeholder="Tìm việc, trang, board"
            placeholderTextColor={theme.colors.textMeta}
            selectionColor={theme.colors.accent}
            value={text}
            onChangeText={props.onChangeText}
            onSubmitEditing={props.onSubmit}
            returnKeyType="search"
            autoFocus
            autoCapitalize="none"
            autoCorrect={false}
            style={{
              flex: 1,
              color: theme.colors.text,
              fontFamily: theme.text.body.fontFamily,
              fontSize: theme.text.body.fontSize,
            }}
          />
          {text.length > 0 ? (
            <IconButton
              icon="X"
              accessibilityLabel="Xoá nội dung đã gõ"
              onPress={() => props.onChangeText("")}
            />
          ) : null}
        </View>
        <Pressable
          accessibilityRole="button"
          accessibilityLabel="Huỷ"
          onPress={props.onCancel}
          style={{
            minHeight: theme.sizes.touchTarget,
            justifyContent: "center",
            paddingHorizontal: theme.spacing[1],
          }}
        >
          <Text variant="subheading" tone="accent">
            Huỷ
          </Text>
        </Pressable>
      </View>
      <ScrollView
        horizontal
        showsHorizontalScrollIndicator={false}
        style={{ flexGrow: 0 }}
        contentContainerStyle={{
          gap: theme.spacing[2],
          paddingHorizontal: theme.spacing[4],
          paddingBottom: theme.spacing[3],
        }}
        accessibilityRole="tablist"
      >
        {SEARCH_FILTERS.map((f) => (
          <Chip
            key={f.id}
            label={
              f.id !== "all" && counts ? `${f.label} ${counts[f.id]}` : f.label
            }
            selected={filter === f.id}
            onPress={() => setFilter(f.id)}
          />
        ))}
      </ScrollView>
      <View
        style={{
          height: theme.borderWidth.hairline,
          backgroundColor: theme.colors.line,
        }}
      />

      <ScrollView
        keyboardShouldPersistTaps="handled"
        contentContainerStyle={{ flexGrow: 1 }}
      >
        {state.kind === "idle" ? (
          props.recent.length > 0 ? (
            <View>
              <View
                style={{
                  flexDirection: "row",
                  alignItems: "center",
                  paddingHorizontal: theme.spacing[4],
                  paddingTop: theme.spacing[4],
                }}
              >
                <Text
                  variant="label"
                  tone="muted"
                  accessibilityRole="header"
                  style={{ flex: 1 }}
                >
                  Tìm gần đây
                </Text>
                <Pressable
                  accessibilityRole="button"
                  accessibilityLabel="Xoá lịch sử tìm kiếm"
                  onPress={props.onClearRecent}
                  style={{
                    minHeight: theme.sizes.touchTarget,
                    justifyContent: "center",
                  }}
                >
                  <Text variant="label" tone="accent">
                    Xoá
                  </Text>
                </Pressable>
              </View>
              {props.recent.map((query) => (
                <Pressable
                  key={query}
                  accessibilityRole="button"
                  accessibilityLabel={`Tìm lại ${query}`}
                  onPress={() => props.onPickRecent(query)}
                  style={{
                    minHeight: theme.sizes.touchTarget + 4,
                    flexDirection: "row",
                    alignItems: "center",
                    gap: theme.spacing[3],
                    paddingHorizontal: theme.spacing[4],
                  }}
                >
                  <ShellIcon name="History" size={18} />
                  <Text variant="body" style={{ flex: 1 }} numberOfLines={1}>
                    {query}
                  </Text>
                  <ShellIcon name="ArrowUpRight" size={18} />
                </Pressable>
              ))}
            </View>
          ) : (
            <EmptyState
              icon="Search"
              title="Tìm việc, trang và board"
              description="Gõ ít nhất 2 ký tự."
            />
          )
        ) : state.kind === "loading" ? (
          <View
            accessibilityLabel="Đang tìm"
            style={{ padding: theme.spacing[4], gap: theme.spacing[4] }}
          >
            {[0, 1, 2, 3].map((i) => (
              <View key={i} style={{ gap: theme.spacing[2] }}>
                <Skeleton width="70%" height={16} />
                <Skeleton width="40%" height={12} />
              </View>
            ))}
          </View>
        ) : state.kind === "error" ? (
          <ErrorState
            title="Không tìm được lúc này"
            description="Kiểm tra kết nối rồi thử lại."
            onRetry={props.onRetry}
          />
        ) : isEmptyResult(state.results) ? (
          <EmptyState
            title={`Không có kết quả cho “${text.trim()}”`}
            description="Thử từ khoá khác hoặc ngắn hơn."
          />
        ) : (
          sectionsFor(state.results, filter).map((section) => (
            <View key={section.id}>
              <View
                style={{
                  flexDirection: "row",
                  gap: theme.spacing[2],
                  paddingHorizontal: theme.spacing[4],
                  paddingTop: theme.spacing[4],
                  paddingBottom: theme.spacing[1],
                }}
              >
                <Text variant="label" tone="muted" accessibilityRole="header">
                  {SECTION_TITLES[section.id]}
                </Text>
                <Text variant="label" tone="muted">
                  {section.hits.length}
                </Text>
              </View>
              {section.hits.map((hit) => (
                <HitRow
                  key={hit.id}
                  hit={hit}
                  query={text}
                  onOpen={() => props.onOpen(hit)}
                />
              ))}
            </View>
          ))
        )}
      </ScrollView>
    </View>
  );
}

/** Text the server is asked about: waits until typing pauses. */
export function useDebouncedText(text: string, delayMs = 250): string {
  const [debounced, setDebounced] = useState(text);
  useEffect(() => {
    const timer = setTimeout(() => setDebounced(text), delayMs);
    return () => clearTimeout(timer);
  }, [text, delayMs]);
  return debounced;
}
