import { useCallback, useMemo, useState } from "react";
import { useQueryClient, type QueryClient } from "@tanstack/react-query";
import { useAccountId } from "@notrelix/query";
import { hapticError, hapticSuccess, useToast } from "@notrelix/ui-mobile";
import {
  inboxQueryKey,
  inboxSummaryQueryKey,
} from "@notrelix/features-workspace/query/keys";
import {
  inboxPath,
  type InboxSummaryDto,
} from "@notrelix/features-workspace/core";
import { useWorkHost } from "@notrelix/work-management-mobile";
import { copy } from "../copy";
import {
  clearSummary,
  decideEntryApproval,
  markAllEntriesRead,
  markEntryRead,
  removeEntry,
  shiftSummary,
  type InboxPages,
} from "../model/inbox-cache";
import type { InboxRow } from "../model/inbox-model";
import { snoozedWhen } from "../model/snooze";

const QUIET = { skipGlobalErrorToast: true } as const;

export interface InboxWrites {
  /** Ids of rows with a write in flight. */
  readonly pending: ReadonlySet<string>;
  readonly markRead: (row: InboxRow) => Promise<void>;
  readonly markUnread: (row: InboxRow) => Promise<void>;
  readonly readAll: () => Promise<void>;
  readonly snooze: (row: InboxRow, until: string) => Promise<void>;
  readonly decide: (
    row: InboxRow,
    decision: "approve" | "reject",
  ) => Promise<void>;
}

interface Snapshot {
  readonly lists: ReturnType<QueryClient["getQueriesData"]>;
  readonly summary: InboxSummaryDto | undefined;
}

/**
 * Every write of the Inbox. Optimistic: the lists and the badge change at once;
 * a refusal puts them back and says so with "Thử lại"; success reads them again
 * (the producer is the one source of truth).
 */
export function useInboxWrites(): InboxWrites {
  const { client, workspaceId, now } = useWorkHost();
  const accountId = useAccountId();
  const queryClient = useQueryClient();
  const toast = useToast();
  const [pending, setPending] = useState<ReadonlySet<string>>(new Set());

  const listsKey = inboxQueryKey(workspaceId);
  const summaryKey = inboxSummaryQueryKey(accountId);

  const run = useCallback(
    async function execute(input: {
      /** Ids shown as pending while the write is on its way. */
      readonly ids: readonly string[];
      readonly optimistic: (
        edit: (
          change: (data: InboxPages | undefined) => InboxPages | undefined,
        ) => void,
        summary: (
          change: (
            data: InboxSummaryDto | undefined,
          ) => InboxSummaryDto | undefined,
        ) => void,
      ) => void;
      readonly send: () => Promise<unknown>;
      readonly success?: string;
      /** Success haptic when the write goes through (an approval). */
      readonly confirms?: boolean;
    }): Promise<void> {
      await Promise.all([
        queryClient.cancelQueries({ queryKey: listsKey }),
        queryClient.cancelQueries({ queryKey: summaryKey }),
      ]);
      const snapshot: Snapshot = {
        lists: queryClient.getQueriesData({ queryKey: listsKey }),
        summary: queryClient.getQueryData<InboxSummaryDto>(summaryKey),
      };
      setPending((now) => new Set([...now, ...input.ids]));
      input.optimistic(
        (change) =>
          queryClient.setQueriesData<InboxPages>(
            { queryKey: listsKey },
            (data) => change(data),
          ),
        (change) =>
          queryClient.setQueryData<InboxSummaryDto | undefined>(
            summaryKey,
            (data) => change(data),
          ),
      );
      const settle = () =>
        setPending((current) => {
          const next = new Set(current);
          for (const id of input.ids) next.delete(id);
          return next;
        });
      try {
        await input.send();
        settle();
        if (input.confirms) hapticSuccess();
        if (input.success)
          toast.show({ message: input.success, tone: "success" });
        await Promise.all([
          queryClient.invalidateQueries({ queryKey: listsKey }),
          queryClient.invalidateQueries({ queryKey: summaryKey }),
        ]);
      } catch {
        for (const [key, data] of snapshot.lists)
          queryClient.setQueryData(key, data);
        queryClient.setQueryData(summaryKey, snapshot.summary);
        settle();
        hapticError();
        toast.show({
          message: copy.toast.failed,
          tone: "danger",
          action: {
            label: copy.actions.retry,
            onPress: () => void execute(input),
          },
        });
      }
    },
    [listsKey, queryClient, summaryKey, toast],
  );

  const post = useCallback(
    (url: string, body: unknown = {}) =>
      client.api.post<void>(url, body, QUIET),
    [client],
  );

  return useMemo<InboxWrites>(
    () => ({
      pending,
      markRead: async (row) => {
        if (!row.unread) return;
        await run({
          ids: [row.id],
          optimistic: (edit, summary) => {
            edit((data) => markEntryRead(data, row.id, false));
            summary((data) => shiftSummary(data, workspaceId, -1));
          },
          send: () => post(inboxPath.entry(workspaceId, row.id, "read")),
        });
      },
      markUnread: async (row) => {
        if (row.unread) return;
        await run({
          ids: [row.id],
          optimistic: (edit, summary) => {
            edit((data) => markEntryRead(data, row.id, true));
            summary((data) => shiftSummary(data, workspaceId, 1));
          },
          send: () => post(inboxPath.entry(workspaceId, row.id, "unread")),
        });
      },
      readAll: () =>
        run({
          ids: [],
          optimistic: (edit, summary) => {
            edit(markAllEntriesRead);
            summary((data) => clearSummary(data, workspaceId));
          },
          send: () => post(inboxPath.readAll(workspaceId)),
          success: copy.toast.allRead,
        }),
      snooze: (row, until) =>
        run({
          ids: [row.id],
          optimistic: (edit, summary) => {
            edit((data) => removeEntry(data, row.id));
            if (row.unread)
              summary((data) => shiftSummary(data, workspaceId, -1));
          },
          send: () =>
            post(inboxPath.entry(workspaceId, row.id, "snooze"), { until }),
          success: copy.toast.snoozed(snoozedWhen(until, now())),
        }),
      decide: async (row, decision) => {
        if (!row.pendingApproval) return;
        const { requestId } = row.pendingApproval;
        await run({
          ids: [row.id],
          optimistic: (edit, summary) => {
            edit((data) =>
              decideEntryApproval(
                data,
                row.id,
                decision === "approve" ? "approved" : "rejected",
              ),
            );
            if (row.unread)
              summary((data) => shiftSummary(data, workspaceId, -1));
          },
          send: () =>
            post(inboxPath.approvalDecision(workspaceId, requestId), {
              decision,
              comment: null,
            }),
          success:
            decision === "approve"
              ? copy.toast.approved
              : copy.toast.changesRequested,
          confirms: decision === "approve",
        });
      },
    }),
    [now, pending, post, run, workspaceId],
  );
}
