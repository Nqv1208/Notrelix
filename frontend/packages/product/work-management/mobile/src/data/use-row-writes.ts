import { useCallback, useReducer, useRef } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { hapticError, useToast } from "@notrelix/ui-mobile";
import {
  completeItem,
  homeFeedKey,
  myWorkExtendedKey,
  setItemBucket,
  setItemDue,
  type MyWorkExtendedDto,
} from "@notrelix/work-management-state";
import { copy } from "../copy";
import { useWorkHost } from "../host/work-host";
import { postponedDueAt } from "../model/due";
import type { WorkRow } from "../model/my-work-model";
import {
  applyRowOp,
  isConflict,
  ledgerReducer,
  type RowOp,
  type WriteLedger,
} from "../model/row-writes";

const TOAST: Record<RowOp["type"], string> = {
  done: copy.write.doneToast,
  due: copy.write.dueToast,
  status: copy.write.statusToast,
};

export interface RowWrites {
  readonly ledger: WriteLedger;
  /** Runs `op` on the row: the feed changes at once, a refusal puts it back and marks the row. */
  readonly run: (row: WorkRow, op: RowOp) => Promise<void>;
  readonly done: (row: WorkRow) => Promise<void>;
  readonly snooze: (row: WorkRow) => Promise<void>;
  readonly retry: (row: WorkRow) => Promise<void>;
  /** "Tải lại" after a conflict: reads the feed again and clears the mark. */
  readonly reload: (row: WorkRow) => Promise<void>;
}

export function useRowWrites(): RowWrites {
  const { client, workspaceId, now } = useWorkHost();
  const queryClient = useQueryClient();
  const toast = useToast();
  const [ledger, dispatch] = useReducer(ledgerReducer, {});
  const ledgerRef = useRef(ledger);
  ledgerRef.current = ledger;

  const refresh = useCallback(
    () =>
      Promise.all([
        queryClient.invalidateQueries({
          queryKey: myWorkExtendedKey(workspaceId),
        }),
        queryClient.invalidateQueries({ queryKey: homeFeedKey(workspaceId) }),
      ]),
    [queryClient, workspaceId],
  );

  const run = useCallback(
    async (row: WorkRow, op: RowOp) => {
      if (ledgerRef.current[row.id]?.status === "pending") return;
      const key = myWorkExtendedKey(workspaceId);
      await queryClient.cancelQueries({ queryKey: key });
      const snapshot = queryClient.getQueryData<MyWorkExtendedDto>(key);
      dispatch({ type: "start", itemId: row.id, op });
      if (snapshot) {
        queryClient.setQueryData<MyWorkExtendedDto>(
          key,
          applyRowOp(snapshot, row.id, op, new Date(now()).toISOString()),
        );
      }
      try {
        if (op.type === "done")
          await completeItem(client.api, {
            itemId: row.id,
            expectedVersion: row.version,
          });
        else if (op.type === "due")
          await setItemDue(client.api, {
            itemId: row.id,
            dueAt: op.dueAt,
            expectedVersion: row.version,
          });
        else
          await setItemBucket(client.api, {
            itemId: row.id,
            boardId: row.boardId,
            bucket: op.bucket,
            versionOf: () => row.version,
          });
        dispatch({ type: "settle", itemId: row.id });
        toast.show({ message: TOAST[op.type], tone: "success" });
        await refresh();
      } catch (error) {
        if (snapshot) queryClient.setQueryData(key, snapshot);
        const conflict = isConflict(error);
        dispatch({ type: "fail", itemId: row.id, op, conflict });
        hapticError();
        if (conflict) await refresh();
      }
    },
    [client, now, queryClient, refresh, toast, workspaceId],
  );

  const retry = useCallback(
    async (row: WorkRow) => {
      const state = ledgerRef.current[row.id];
      if (!state) return;
      dispatch({ type: "settle", itemId: row.id });
      await run(row, state.op);
    },
    [run],
  );

  const reload = useCallback(
    async (row: WorkRow) => {
      dispatch({ type: "settle", itemId: row.id });
      await refresh();
    },
    [refresh],
  );

  const done = useCallback((row: WorkRow) => run(row, { type: "done" }), [run]);
  const snooze = useCallback(
    (row: WorkRow) =>
      run(row, { type: "due", dueAt: postponedDueAt(row.dueAt, now()) }),
    [run, now],
  );

  return { ledger, run, done, snooze, retry, reload };
}
