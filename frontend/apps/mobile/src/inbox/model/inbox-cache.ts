import type { InfiniteData } from "@tanstack/react-query";
import type {
  InboxSummaryDto,
  WorkspaceInboxResponse,
} from "@notrelix/features-workspace/core";

/** The Inbox list cache: the producer's raw pages, one query per list view. */
export type InboxPages = InfiniteData<WorkspaceInboxResponse | null, string>;
type RawEntry = NonNullable<WorkspaceInboxResponse>["items"] extends
  readonly (infer E)[] | null | undefined
  ? E
  : never;

const mapPages = (
  data: InboxPages | undefined,
  edit: (items: readonly RawEntry[]) => RawEntry[],
): InboxPages | undefined =>
  data && {
    ...data,
    pages: data.pages.map((page) =>
      page ? { ...page, items: edit(page.items ?? []) } : page,
    ),
  };

export const markEntryRead = (
  data: InboxPages | undefined,
  id: string,
  unread: boolean,
) =>
  mapPages(data, (items) =>
    items.map((entry) => (entry.id === id ? { ...entry, unread } : entry)),
  );

export const markAllEntriesRead = (data: InboxPages | undefined) =>
  mapPages(data, (items) =>
    items.map((entry) => ({ ...entry, unread: false })),
  );

/** The entry leaves this list (snoozed or done). */
export const removeEntry = (data: InboxPages | undefined, id: string) =>
  mapPages(data, (items) => items.filter((entry) => entry.id !== id));

export const decideEntryApproval = (
  data: InboxPages | undefined,
  id: string,
  status: "approved" | "rejected",
) =>
  mapPages(data, (items) =>
    items.map((entry) =>
      entry.id === id && entry.approval
        ? { ...entry, unread: false, approval: { ...entry.approval, status } }
        : entry,
    ),
  );

/** The badge counts after `delta` entries were read (negative) or unread (positive) in one workspace. */
export function shiftSummary(
  summary: InboxSummaryDto | undefined,
  workspaceId: string,
  delta: number,
): InboxSummaryDto | undefined {
  if (!summary) return summary;
  const perWorkspace = summary.perWorkspace.map((row) =>
    row.workspaceId === workspaceId
      ? { ...row, unread: Math.max(0, row.unread + delta) }
      : row,
  );
  return {
    perWorkspace,
    total: perWorkspace.reduce((sum, row) => sum + row.unread, 0),
  };
}

export function clearSummary(
  summary: InboxSummaryDto | undefined,
  workspaceId: string,
): InboxSummaryDto | undefined {
  const mine = summary?.perWorkspace.find(
    (row) => row.workspaceId === workspaceId,
  );
  return mine ? shiftSummary(summary, workspaceId, -mine.unread) : summary;
}
