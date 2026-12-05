import { useCallback, useRef, useState } from "react";
import { useQueryClient } from "@tanstack/react-query";
import {
  updateCardInFullBoard,
  type FullBoardResponse,
} from "@notrelix/work-management-core";
import { hapticError, useToast } from "@notrelix/ui-mobile";
import {
  homeFeedKey,
  myWorkExtendedKey,
  newIdempotencyKey,
  useWorkManagementServices,
  wmQueryKeys,
  type KanbanWriteFailure,
} from "@notrelix/work-management-state";
import { copy } from "../copy";
import { useWorkHost } from "../host/work-host";
import type { BoardCardView, BoardPerson } from "../model/board-model";
import { postponedDueAt } from "../model/due";
import { isConflict } from "../model/row-writes";
import type { BoardData } from "./use-board";

type RawCard = FullBoardResponse["groups"][number]["cards"][number];

export interface CardWrite {
  readonly status: "pending" | "failed" | "conflict";
}

export interface CardLedger {
  readonly writes: Readonly<Record<string, CardWrite>>;
  readonly start: (cardId: string, retry: () => void) => void;
  readonly clear: (cardId: string) => void;
  readonly fail: (cardId: string, conflict: boolean) => void;
  readonly retry: (cardId: string) => void;
  /** Hook-level failures of the lane writes (status), already rolled back by the state hook. */
  readonly onWriteError: (failure: KanbanWriteFailure) => void;
}

/** Writes in flight or refused, by card id; a refused one keeps what it needs to be tried again. */
export function useCardLedger(): CardLedger {
  const [writes, setWrites] = useState<Record<string, CardWrite>>({});
  const retries = useRef(new Map<string, () => void>());
  const set = useCallback((cardId: string, write: CardWrite | null) => {
    setWrites((current) => {
      if (write) return { ...current, [cardId]: write };
      const { [cardId]: _gone, ...rest } = current;
      return rest;
    });
  }, []);
  const toast = useToast();
  return {
    writes,
    start: (cardId, retry) => {
      retries.current.set(cardId, retry);
      set(cardId, { status: "pending" });
    },
    clear: (cardId) => {
      retries.current.delete(cardId);
      set(cardId, null);
    },
    fail: (cardId, conflict) => {
      hapticError();
      set(cardId, { status: conflict ? "conflict" : "failed" });
    },
    retry: (cardId) => {
      const run = retries.current.get(cardId);
      set(cardId, null);
      run?.();
    },
    onWriteError: (failure) => {
      if (!failure.cardId) {
        toast.show({ message: copy.quickAdd.failed, tone: "danger" });
        return;
      }
      hapticError();
      set(failure.cardId, {
        status:
          failure.conflict !== undefined || isConflict(failure.error)
            ? "conflict"
            : "failed",
      });
    },
  };
}

export interface CardWrites {
  readonly changeStatus: (card: BoardCardView, optionId: string) => void;
  readonly changeDue: (card: BoardCardView, dueAt: string | null) => void;
  readonly snooze: (card: BoardCardView) => void;
  readonly changeAssignees: (
    card: BoardCardView,
    people: readonly BoardPerson[],
  ) => void;
  /** "Tải lại" after a conflict: the board is read again and the mark goes. */
  readonly reload: (cardId: string) => void;
}

/** The writes a card of the board takes: status (state hook), due and assignees (optimistic on the board read). */
export function useCardWrites(
  boardId: string,
  data: BoardData,
  ledger: CardLedger,
): CardWrites {
  const { workspaceId, now } = useWorkHost();
  const { cards } = useWorkManagementServices();
  const queryClient = useQueryClient();
  const toast = useToast();
  const boardKey = wmQueryKeys.fullBoard(workspaceId, boardId);

  const refresh = useCallback(
    () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: boardKey }),
        queryClient.invalidateQueries({
          queryKey: myWorkExtendedKey(workspaceId),
        }),
        queryClient.invalidateQueries({ queryKey: homeFeedKey(workspaceId) }),
      ]),
    [boardKey, queryClient, workspaceId],
  );

  const changeStatus = useCallback(
    (card: BoardCardView, optionId: string) => {
      if (card.laneOptionId === optionId) return;
      ledger.start(card.id, () => changeStatus(card, optionId));
      data.updateStatus(card.id, optionId, () => {
        ledger.clear(card.id);
        toast.show({ message: copy.write.statusToast, tone: "success" });
      });
    },
    [data.updateStatus, ledger.start, ledger.clear, toast],
  );

  /** A write on one field of the card: the board read changes at once, a refusal puts it back. */
  const runField = useCallback(
    async (
      card: BoardCardView,
      apply: (raw: RawCard) => RawCard,
      send: (version: number) => Promise<unknown>,
      done: string,
    ) => {
      ledger.start(card.id, () => void runField(card, apply, send, done));
      await queryClient.cancelQueries({ queryKey: boardKey });
      const snapshot = queryClient.getQueryData<FullBoardResponse>(boardKey);
      queryClient.setQueryData<FullBoardResponse | undefined>(
        boardKey,
        updateCardInFullBoard(snapshot, card.id, apply),
      );
      try {
        await send(card.version);
        ledger.clear(card.id);
        toast.show({ message: done, tone: "success" });
        await refresh();
      } catch (error) {
        queryClient.setQueryData(boardKey, snapshot);
        const conflict = isConflict(error);
        ledger.fail(card.id, conflict);
        if (conflict) await refresh();
      }
    },
    [
      boardKey,
      ledger.start,
      ledger.clear,
      ledger.fail,
      queryClient,
      refresh,
      toast,
    ],
  );

  const changeDue = useCallback(
    (card: BoardCardView, dueAt: string | null) =>
      void runField(
        card,
        (raw) => ({ ...raw, dueAt, dueDate: dueAt ?? undefined }),
        (version) =>
          cards.updateCard(
            card.id,
            { dueDate: dueAt },
            { expectedVersion: version, idempotencyKey: newIdempotencyKey() },
          ),
        copy.write.dueToast,
      ),
    [cards, runField],
  );

  const changeAssignees = useCallback(
    (card: BoardCardView, people: readonly BoardPerson[]) =>
      void runField(
        card,
        (raw) => ({
          ...raw,
          members: people.map((p) => ({
            id: p.userId,
            userId: p.userId,
            name: p.name,
            initials: p.name.slice(0, 2).toUpperCase(),
            color: "",
          })),
        }),
        (version) =>
          cards.setAssignees(
            card.id,
            people.map((p) => p.userId),
            card.assignees.map((p) => p.userId),
            version,
          ),
        copy.write.assigneeToast,
      ),
    [cards, runField],
  );

  return {
    changeStatus,
    changeDue,
    snooze: (card) => changeDue(card, postponedDueAt(card.dueAt, now())),
    changeAssignees,
    reload: (cardId) => {
      ledger.clear(cardId);
      void refresh();
    },
  };
}
