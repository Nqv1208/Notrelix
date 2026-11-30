import { useCallback, useRef, useState } from "react";
import { useQueryClient } from "@tanstack/react-query";
import type { CardDetail, CardMember } from "@notrelix/work-management-core";
import { hapticError, useToast } from "@notrelix/ui-mobile";
import {
  homeFeedKey,
  myWorkExtendedKey,
  newIdempotencyKey,
  useWorkManagementServices,
  wmQueryKeys,
} from "@notrelix/work-management-state";
import { copy } from "../copy";
import { useWorkHost } from "../host/work-host";
import type { PersonChoice, StatusChoice } from "../model/item-model";
import { isConflict } from "../model/row-writes";

export type ItemOp =
  | { readonly field: "status"; readonly choice: StatusChoice }
  | { readonly field: "due"; readonly dueAt: string | null }
  | { readonly field: "assignee"; readonly people: readonly PersonChoice[] };

export type ItemWriteState =
  | { readonly status: "idle" }
  | {
      readonly status: "pending" | "failed" | "conflict";
      readonly op: ItemOp;
    };

const asMember = (person: PersonChoice): CardMember => ({
  id: person.userId,
  userId: person.userId,
  name: person.name,
  initials: person.name.slice(0, 2).toUpperCase(),
  color: "",
});

/** The detail as it will read once `op` lands. */
export function applyItemOp(card: CardDetail, op: ItemOp): CardDetail {
  switch (op.field) {
    case "status":
      return {
        ...card,
        status: op.choice.optionId,
        statusOptionId: op.choice.optionId,
      };
    case "due":
      return { ...card, dueAt: op.dueAt, dueDate: op.dueAt ?? undefined };
    case "assignee":
      return { ...card, members: op.people.map(asMember) };
  }
}

const TOAST: Record<ItemOp["field"], string> = {
  status: copy.write.statusToast,
  due: copy.write.dueToast,
  assignee: copy.write.assigneeToast,
};

/** One optimistic write at a time on the open item: pending, then failed with retry or a conflict to reload. */
export function useItemWrites(itemId: string, onConflict: () => void) {
  const { workspaceId } = useWorkHost();
  const { cards } = useWorkManagementServices();
  const queryClient = useQueryClient();
  const toast = useToast();
  const [state, setState] = useState<ItemWriteState>({ status: "idle" });
  const busy = useRef(false);

  const run = useCallback(
    async (op: ItemOp) => {
      if (busy.current) return;
      const key = wmQueryKeys.cardDetail(workspaceId, itemId);
      await queryClient.cancelQueries({ queryKey: key });
      const snapshot = queryClient.getQueryData<CardDetail>(key);
      if (!snapshot) return;
      busy.current = true;
      setState({ status: "pending", op });
      queryClient.setQueryData<CardDetail>(key, applyItemOp(snapshot, op));
      const version = snapshot.version ?? 0;
      try {
        if (op.field === "status")
          await cards.updateStatus(itemId, op.choice.optionId, version);
        else if (op.field === "due")
          await cards.updateCard(
            itemId,
            { dueDate: op.dueAt },
            {
              expectedVersion: version,
              idempotencyKey: newIdempotencyKey(),
            },
          );
        else
          await cards.setAssignees(
            itemId,
            op.people.map((p) => p.userId),
            snapshot.members.map((m) => m.userId),
            version,
          );
        setState({ status: "idle" });
        toast.show({ message: TOAST[op.field], tone: "success" });
        await Promise.all([
          queryClient.invalidateQueries({ queryKey: key }),
          queryClient.invalidateQueries({
            queryKey: wmQueryKeys.cardActivity(workspaceId, itemId),
          }),
          queryClient.invalidateQueries({
            queryKey: myWorkExtendedKey(workspaceId),
          }),
          queryClient.invalidateQueries({ queryKey: homeFeedKey(workspaceId) }),
          queryClient.invalidateQueries({
            queryKey: wmQueryKeys.fullBoard(workspaceId, snapshot.boardId),
          }),
        ]);
      } catch (error) {
        queryClient.setQueryData(key, snapshot);
        const conflict = isConflict(error);
        setState({ status: conflict ? "conflict" : "failed", op });
        hapticError();
        if (conflict) onConflict();
      } finally {
        busy.current = false;
      }
    },
    [cards, itemId, onConflict, queryClient, toast, workspaceId],
  );

  const retry = useCallback(() => {
    if (state.status === "idle") return;
    const { op } = state;
    setState({ status: "idle" });
    void run(op);
  }, [run, state]);

  const dismiss = useCallback(() => setState({ status: "idle" }), []);

  return { state, run, retry, dismiss };
}
