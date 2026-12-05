import type { PageActivityEntryDtoApi } from "@notrelix/docs-state";
import { fillDocCopy, type DocPageCopy } from "./doc-page.copy";
import { dayMonth, editedAtLabel } from "./doc-page-mapping";
import type { DocActivityEntry, DocActivityPanel } from "./doc-page-models";

/** The phrase for a fact in the reader's language; an unknown type falls back to the server's English phrase. */
function phraseOf(entry: PageActivityEntryDtoApi, copy: DocPageCopy): string {
  const a = copy.activity;
  switch (entry.type) {
    case "docs.page-renamed":
      return entry.change?.from && entry.change?.to
        ? fillDocCopy(a.renamedFromTo, {
            from: entry.change.from,
            to: entry.change.to,
          })
        : a.renamed;
    case "docs.page-moved":
      return a.moved;
    case "docs.page-trashed":
      return a.trashed;
    case "docs.page-restored":
      return a.restored;
    case "docs.page-created":
      return a.created;
    // A reply keeps the server's wording ("replied to a comment").
    case "docs.page-commented":
      return entry.action === "replied to a comment"
        ? entry.action
        : a.commented;
    case "docs.page-comment-resolved":
      return a.commentResolved;
    default:
      return entry.action;
  }
}

/** The page's activity as the Activity tab lists it (newest first, as the server sends it). */
export function toActivityEntries(
  entries: readonly PageActivityEntryDtoApi[],
  copy: DocPageCopy,
): DocActivityEntry[] {
  return entries.map((entry) => {
    const date = new Date(entry.createdAt);
    const time = Number.isNaN(date.getTime())
      ? ""
      : `${dayMonth(date)} ${String(date.getHours()).padStart(2, "0")}:${String(date.getMinutes()).padStart(2, "0")}`;
    return {
      id: entry.id,
      actor: entry.actorName?.trim() || copy.activity.someone,
      phrase: phraseOf(entry, copy),
      at: entry.createdAt,
      when: time,
    };
  });
}

/** What the Activity tab shows for the feed query: a refetch that fails keeps the lines it has. */
export function activityStatusOf(query: {
  readonly isLoading: boolean;
  readonly isError: boolean;
  readonly hasData: boolean;
}): DocActivityPanel["status"] {
  if (query.hasData) return "ready";
  if (query.isError) return "error";
  return query.isLoading ? "loading" : "ready";
}

/**
 * The header's "edited by / edited at": the newest entry of the page's activity feed, else the page's own
 * `updatedAt` with no name (the feed is empty or failed).
 */
export function editedLineOf(
  entries: readonly PageActivityEntryDtoApi[],
  updatedAt: string,
  copy: DocPageCopy,
  now: Date,
  nameOf: (actorId: string) => string,
): { readonly by: string | null; readonly at: string | null } {
  const newest = entries.reduce<PageActivityEntryDtoApi | undefined>(
    (best, entry) => (!best || entry.createdAt > best.createdAt ? entry : best),
    undefined,
  );
  if (newest)
    return {
      by: newest.actorName?.trim() || nameOf(newest.actorId),
      at: editedAtLabel(copy, newest.createdAt, now),
    };
  return {
    by: null,
    at: updatedAt ? editedAtLabel(copy, updatedAt, now) : null,
  };
}
