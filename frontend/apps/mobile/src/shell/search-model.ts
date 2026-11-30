import type { SearchHit, SearchResults } from "./shell-api";

export const SEARCH_FILTERS = [
  { id: "all", label: "Tất cả" },
  { id: "work", label: "Công việc" },
  { id: "docs", label: "Trang" },
  { id: "boards", label: "Board" },
] as const;
export type SearchFilter = (typeof SEARCH_FILTERS)[number]["id"];

export const SECTION_TITLES: Record<Exclude<SearchFilter, "all">, string> = {
  work: "Công việc",
  docs: "Trang",
  boards: "Board",
};

export function resultCounts(
  results: SearchResults,
): Record<Exclude<SearchFilter, "all">, number> {
  return {
    work: results.work.length,
    docs: results.docs.length,
    boards: results.boards.length,
  };
}

export function sectionsFor(
  results: SearchResults,
  filter: SearchFilter,
): {
  id: Exclude<SearchFilter, "all">;
  title: string;
  hits: readonly SearchHit[];
}[] {
  return (["work", "docs", "boards"] as const)
    .filter((id) => filter === "all" || filter === id)
    .map((id) => ({ id, title: SECTION_TITLES[id], hits: results[id] }))
    .filter((section) => section.hits.length > 0);
}

export const isEmptyResult = (results: SearchResults) =>
  results.work.length + results.docs.length + results.boards.length === 0;

/** Splits `text` around the first case-insensitive match of `query`, so the match can be drawn marked. */
export function highlightParts(
  text: string,
  query: string,
): { text: string; match: boolean }[] {
  const needle = query.trim().toLowerCase();
  const at = needle ? text.toLowerCase().indexOf(needle) : -1;
  if (at < 0) return [{ text, match: false }];
  return [
    { text: text.slice(0, at), match: false },
    { text: text.slice(at, at + needle.length), match: true },
    { text: text.slice(at + needle.length), match: false },
  ].filter((part) => part.text.length > 0);
}

const MAX_RECENT = 8;

/** The newest search first, no duplicates, at most eight. */
export function withRecent(recent: readonly string[], query: string): string[] {
  const text = query.trim();
  if (!text) return [...recent];
  return [
    text,
    ...recent.filter((r) => r.toLowerCase() !== text.toLowerCase()),
  ].slice(0, MAX_RECENT);
}
