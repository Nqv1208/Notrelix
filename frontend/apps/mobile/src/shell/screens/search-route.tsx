import React, { useState } from "react";
import { useRouter } from "expo-router";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import type { PreferencesStore } from "../preferences-storage";
import { withRecent } from "../search-model";
import type { SearchHit } from "../shell-api";
import { MIN_SEARCH_LENGTH, useSearchQuery } from "../shell-queries";
import { useWorkspaces } from "../workspace-store";
import {
  SearchView,
  useDebouncedText,
  type SearchState,
} from "./search-screen";

/** Where a hit opens: a work item on the item screen, a Board on the Board screen, a doc on the document screen. */
export function hrefForHit(hit: SearchHit) {
  if (hit.kind === "doc") {
    return { pathname: "/doc/[id]", params: { id: hit.id } } as const;
  }
  if (hit.kind === "work") {
    return { pathname: "/item/[id]", params: { id: hit.id } } as const;
  }
  return { pathname: "/board/[id]", params: { id: hit.id } } as const;
}

export function SearchRoute({
  preferences,
}: {
  preferences: PreferencesStore;
}): React.ReactNode {
  const router = useRouter();
  const insets = useSafeAreaInsets();
  const { active } = useWorkspaces();
  const [text, setText] = useState("");
  const [recent, setRecent] = useState(() => preferences.read().recentSearches);
  const debounced = useDebouncedText(text);
  const query = useSearchQuery(active?.id ?? null, debounced);

  const remember = (value: string) => {
    const next = withRecent(recent, value);
    setRecent(next);
    preferences.write({ recentSearches: next });
  };

  const typedEnough = text.trim().length >= MIN_SEARCH_LENGTH;
  const state: SearchState = !typedEnough
    ? { kind: "idle" }
    : query.isError
      ? { kind: "error" }
      : query.data && debounced.trim() === text.trim()
        ? { kind: "results", results: query.data }
        : { kind: "loading" };

  return (
    <SearchView
      text={text}
      onChangeText={setText}
      onSubmit={() => remember(text)}
      onCancel={() => router.back()}
      state={state}
      recent={recent}
      onPickRecent={setText}
      onClearRecent={() => {
        setRecent([]);
        preferences.write({ recentSearches: [] });
      }}
      onOpen={(hit) => {
        remember(text);
        router.push(hrefForHit(hit));
      }}
      onRetry={() => void query.refetch()}
      topInset={insets.top}
    />
  );
}
