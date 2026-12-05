import type {
  MyWorkExtendedDto,
  MyWorkItemExtDto,
  WorkBucketDto,
} from "@notrelix/work-management-state";
import { copy } from "../copy";

/** What a member can do to a row of My work or Home. */
export type RowOp =
  | { readonly type: "done" }
  | { readonly type: "due"; readonly dueAt: string | null }
  | { readonly type: "status"; readonly bucket: WorkBucketDto };

export type WriteStatus = "pending" | "failed" | "conflict";

export interface WriteState {
  readonly status: WriteStatus;
  readonly op: RowOp;
}

/** Writes in flight or refused, by item id. */
export type WriteLedger = Readonly<Record<string, WriteState>>;

export type LedgerEvent =
  | { readonly type: "start"; readonly itemId: string; readonly op: RowOp }
  | { readonly type: "settle"; readonly itemId: string }
  | {
      readonly type: "fail";
      readonly itemId: string;
      readonly op: RowOp;
      readonly conflict: boolean;
    };

export function ledgerReducer(
  ledger: WriteLedger,
  event: LedgerEvent,
): WriteLedger {
  if (event.type === "settle") {
    const { [event.itemId]: _gone, ...rest } = ledger;
    return rest;
  }
  return {
    ...ledger,
    [event.itemId]:
      event.type === "start"
        ? { status: "pending", op: event.op }
        : { status: event.conflict ? "conflict" : "failed", op: event.op },
  };
}

/** The caption under a row whose write is not settled; null for a clean row. */
export function writeCaption(state: WriteState | undefined): string | null {
  if (!state) return null;
  return state.status === "pending"
    ? copy.write.pending
    : state.status === "conflict"
      ? copy.write.conflict
      : copy.write.failed;
}

function patch(
  list: readonly MyWorkItemExtDto[],
  itemId: string,
  change: (item: MyWorkItemExtDto) => MyWorkItemExtDto,
): MyWorkItemExtDto[] {
  return list.map((item) => (item.id === itemId ? change(item) : item));
}

/**
 * The feed as it will read once the write lands, so the row answers at once.
 * A failed write restores the snapshot the caller kept (nothing is merged back).
 */
export function applyRowOp(
  data: MyWorkExtendedDto,
  itemId: string,
  op: RowOp,
  nowIso: string,
): MyWorkExtendedDto {
  const item = data.items.find((entry) => entry.id === itemId);
  if (!item) return data;
  switch (op.type) {
    case "done":
      return {
        ...data,
        items: data.items.filter((entry) => entry.id !== itemId),
        done: [
          {
            ...item,
            completedAt: nowIso,
            status: item.status
              ? { ...item.status, bucket: "done", label: copy.status.done }
              : null,
          },
          ...data.done,
        ],
      };
    case "due":
      return {
        ...data,
        items: patch(data.items, itemId, (entry) => ({
          ...entry,
          dueAt: op.dueAt,
        })),
      };
    case "status":
      return {
        ...data,
        items: patch(data.items, itemId, (entry) => ({
          ...entry,
          status: {
            optionId: entry.status?.optionId ?? "",
            label: copy.status[op.bucket],
            bucket: op.bucket,
          },
        })),
      };
  }
}

/** Whether a failure is the server refusing a stale version (412 / conflict). */
export function isConflict(error: unknown): boolean {
  const e = error as { status?: unknown; kind?: unknown } | null;
  return e?.status === 412 || e?.kind === "conflict";
}

/** Whether the failure means the device has no connection. */
export function isOffline(error: unknown): boolean {
  return (error as { kind?: unknown } | null)?.kind === "network";
}
