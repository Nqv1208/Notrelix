import type { QueryClient } from "@tanstack/react-query";
import {
  updateCardInFullBoard,
  type Card,
  type CardDetail,
  type FullBoardResponse,
} from "@notrelix/work-management-core";
import { findBoardCard, restoreBoardCard } from "../cache/card-restore";
import { takeWriteTurn, workspaceQueryKey } from "@notrelix/query";
import { wmQueryKeys } from "../queries/keys";
import {
  isVersionConflict,
  reportItemConflict,
  conflictDetailOf,
} from "../queries/use-item-conflict";

/**
 * In-flight card commands per board read, per query client. The board read
 * is refetched only when the last of them settles, so a refetch never wipes
 * the optimistic state of a write that is still pending.
 */
const pendingByClient = new WeakMap<QueryClient, Map<string, number>>();

function pendingFor(queryClient: QueryClient): Map<string, number> {
  let pending = pendingByClient.get(queryClient);
  if (!pending) {
    pending = new Map();
    pendingByClient.set(queryClient, pending);
  }
  return pending;
}

/** The answer never arrived (no response, or a gateway failure), so the server may have applied the write. */
export function outcomeUnknown(error: unknown): boolean {
  const status = (error as { status?: unknown } | null)?.status;
  return typeof status !== "number" || status >= 500;
}

export interface CardCommandContext {
  readonly correlationId: string;
  readonly idempotencyKey: string;
}

/**
 * A command id that is unique across reloads and tabs: it doubles as the
 * idempotency key, and a key reused with another payload is a conflict.
 */
export function cardCommandId(kind: string, subject: string): string {
  return `${kind}:${subject}:${crypto.randomUUID()}`;
}

/** What a write names when its turn has come. */
export interface CardWriteTurn {
  /** The version the server is expected to have (see `CardCommand.seenVersion`); 0 when the command names none. */
  readonly expectedVersion: number;
  /** A write made of several requests tells each version the server answered, so a failure half way is not forgotten. */
  readonly wrote: (version: number) => void;
}

export interface CardCommand<T> {
  readonly queryClient: QueryClient;
  readonly workspaceId: string;
  readonly boardId: string;
  readonly cardId: string;
  /** Names the command in its id (`kind:cardId:uuid`). */
  readonly kind: string;
  /**
   * The item version the screen showed when the change was made. The write names
   * this version, or, when an earlier write of this person to the item was still
   * waiting then, the version that one left behind.
   */
  readonly seenVersion?: number | undefined;
  /** The same operation sent again with its old key: it names the same version as the first time. */
  readonly repeats?: boolean | undefined;
  readonly applyBoard: (board: FullBoardResponse) => FullBoardResponse;
  readonly applyDetail?: (detail: CardDetail) => CardDetail;
  /** Sends the write. An answer that carries `version` tells the item's new version. */
  readonly send: (
    context: CardCommandContext,
    turn: CardWriteTurn,
  ) => Promise<T>;
  /** Runs after success, before the reads are refetched. */
  readonly reconcile?: (result: T) => void;
}

/** A write that is on the screen and not answered yet. */
interface DrawnWrite {
  readonly applyBoard: (board: FullBoardResponse) => FullBoardResponse;
  readonly applyDetail?: ((detail: CardDetail) => CardDetail) | undefined;
  /** The item just before this write was drawn: what the screen goes back to when it fails. */
  cardBefore: Card | undefined;
  detailBefore: CardDetail | undefined;
}

/** The unanswered writes of one item, in the order they were made. */
interface ItemWrites {
  readonly drawn: DrawnWrite[];
  unanswered: number;
  /** Settles when the last of them is answered and the item was read again. */
  readonly readAgain: Promise<void>;
  readonly finish: () => void;
}

const itemWritesByClient = new WeakMap<QueryClient, Map<string, ItemWrites>>();

function itemWritesFor(
  queryClient: QueryClient,
  row: string,
): { readonly writes: ItemWrites; readonly forget: () => void } {
  let items = itemWritesByClient.get(queryClient);
  if (!items) {
    items = new Map();
    itemWritesByClient.set(queryClient, items);
  }
  let writes = items.get(row);
  if (!writes) {
    let finish: () => void = () => undefined;
    const readAgain = new Promise<void>((resolve) => (finish = resolve));
    writes = { drawn: [], unanswered: 0, readAgain, finish };
    items.set(row, writes);
  }
  const known = items;
  return { writes, forget: () => void known.delete(row) };
}

/** The line of one item: every screen that writes to it stands in the same one. */
export function itemRow(workspaceId: string, itemId: string): string {
  return JSON.stringify(["item", workspaceId, itemId]);
}

/** The answered version of a write, when the server sent one. */
function versionIn(result: unknown): number | undefined {
  const version = (result as { version?: unknown } | null | undefined)?.version;
  return typeof version === "number" && version > 0 ? version : undefined;
}

interface ItemPlace {
  readonly workspaceId: string;
  readonly boardId: string;
  readonly cardId: string;
}

/** The item has a new version: the screen's reads and what a later failure goes back to name it. */
function itemNowAt(
  queryClient: QueryClient,
  { workspaceId, boardId, cardId }: ItemPlace,
  version: number,
) {
  const withVersion = <V extends Card>(value: V): V => ({ ...value, version });
  queryClient.setQueryData<FullBoardResponse | undefined>(
    wmQueryKeys.fullBoard(workspaceId, boardId),
    (current) => updateCardInFullBoard(current, cardId, withVersion),
  );
  queryClient.setQueryData<CardDetail | undefined>(
    wmQueryKeys.cardDetail(workspaceId, cardId),
    (current) => (current ? withVersion(current) : current),
  );
  const waiting = itemWritesByClient
    .get(queryClient)
    ?.get(itemRow(workspaceId, cardId));
  for (const write of waiting?.drawn ?? []) {
    if (write.cardBefore) write.cardBefore = withVersion(write.cardBefore);
    if (write.detailBefore)
      write.detailBefore = withVersion(write.detailBefore);
  }
}

/**
 * Sends a write that is not drawn before it is answered (complete, reopen,
 * restore) in the item's line: after the person's earlier changes to the item,
 * with the version they left behind (see `runCardCommand`).
 */
export async function sendInItemLine<T>(
  queryClient: QueryClient,
  item: ItemPlace & { readonly seenVersion: number },
  send: (expectedVersion: number) => Promise<T>,
): Promise<T> {
  const row = itemRow(item.workspaceId, item.cardId);
  const turn = takeWriteTurn(queryClient, [row]);
  try {
    await turn.ready;
    const result = await turn.answer(
      send(turn.versionOf(row, item.seenVersion)),
    );
    const version = versionIn(result);
    if (version !== undefined) {
      turn.left(row, version);
      itemNowAt(queryClient, item, version);
    }
    return result;
  } finally {
    turn.end();
  }
}

/**
 * One optimistic write to one card: the board read (and the item detail when
 * `applyDetail` is given) take the change at once.
 *
 * Writes to the same item are sent one after another, each with the version the
 * one before it left behind, so a quick second change is not refused as if
 * someone else had made the first. When someone else did change the item, the
 * waiting writes still name the old version and are refused too: each one is
 * reported, none is sent over the other person's change. Writes to different
 * items do not wait for each other. A write with no answer in time fails like
 * one that lost its connection (`WriteUnansweredError`), and the next one goes.
 *
 * A failure takes only this change off the card, keeps the person's later ones
 * and other cards' in-flight changes, and rethrows. The item detail and the
 * item's history are read again when the item's last write settles; the board
 * read when the last in-flight command on the board does.
 */
export async function runCardCommand<T>({
  queryClient,
  workspaceId,
  boardId,
  cardId,
  kind,
  seenVersion,
  repeats,
  applyBoard,
  applyDetail,
  send,
  reconcile,
}: CardCommand<T>): Promise<T> {
  const boardKey = wmQueryKeys.fullBoard(workspaceId, boardId);
  const detailKey = wmQueryKeys.cardDetail(workspaceId, cardId);
  const activityKey = wmQueryKeys.cardActivity(workspaceId, cardId);
  const row = itemRow(workspaceId, cardId);
  const turn = takeWriteTurn(queryClient, [row]);
  const { writes, forget } = itemWritesFor(queryClient, row);
  writes.unanswered += 1;
  const pending = pendingFor(queryClient);
  const boardHash = JSON.stringify(boardKey);
  pending.set(boardHash, (pending.get(boardHash) ?? 0) + 1);

  const readBoard = () => queryClient.getQueryData<FullBoardResponse>(boardKey);
  const readDetail = () => queryClient.getQueryData<CardDetail>(detailKey);
  const draw = (write: DrawnWrite) => {
    const board = readBoard();
    const detail = readDetail();
    write.cardBefore = findBoardCard(board, cardId);
    write.detailBefore = detail;
    if (board) queryClient.setQueryData(boardKey, write.applyBoard(board));
    if (detail && write.applyDetail)
      queryClient.setQueryData(detailKey, write.applyDetail(detail));
  };
  const mine: DrawnWrite = {
    applyBoard,
    applyDetail,
    cardBefore: undefined,
    detailBefore: undefined,
  };
  /** Takes this write off the screen; the person's later ones are drawn again on what is left. */
  const undraw = () => {
    const at = writes.drawn.indexOf(mine);
    if (at < 0) return;
    const later = writes.drawn.slice(at + 1);
    queryClient.setQueryData<FullBoardResponse | undefined>(
      boardKey,
      (current) => restoreBoardCard(current, cardId, mine.cardBefore),
    );
    if (mine.detailBefore && [mine, ...later].some((w) => w.applyDetail))
      queryClient.setQueryData(detailKey, mine.detailBefore);
    later.forEach(draw);
  };
  let refusedAsStale = false;
  try {
    await Promise.all([
      queryClient.cancelQueries({ queryKey: boardKey }),
      queryClient.cancelQueries({ queryKey: detailKey }),
    ]);
    draw(mine);
    writes.drawn.push(mine);
    await turn.ready;
    const seen = seenVersion ?? 0;
    const expectedVersion = repeats ? seen : turn.versionOf(row, seen);
    if (repeats) turn.left(row, seen);
    const id = cardCommandId(kind, cardId);
    const result = await turn.answer(
      send(
        { correlationId: id, idempotencyKey: id },
        { expectedVersion, wrote: (version) => turn.left(row, version) },
      ),
    );
    const version = versionIn(result);
    if (version !== undefined) {
      turn.left(row, version);
      itemNowAt(queryClient, { workspaceId, boardId, cardId }, version);
    }
    reconcile?.(result);
    return result;
  } catch (error) {
    undraw();
    // A stale version is refused: the open card says someone else changed it.
    if (isVersionConflict(error)) {
      refusedAsStale = true;
      reportItemConflict(
        queryClient,
        workspaceId,
        cardId,
        conflictDetailOf(error),
      );
    }
    throw error;
  } finally {
    const at = writes.drawn.indexOf(mine);
    if (at >= 0) writes.drawn.splice(at, 1);
    turn.end();
    writes.unanswered -= 1;
    const lastOfItem = writes.unanswered === 0;
    if (lastOfItem) forget();
    const left = (pending.get(boardHash) ?? 1) - 1;
    if (left > 0) pending.set(boardHash, left);
    else pending.delete(boardHash);
    // Whether the item is archived or completed is read again with it.
    const lifecycleKey = workspaceQueryKey(
      workspaceId,
      "work-management",
      "item-lifecycle",
      cardId,
    );
    const keys = [
      ...(left > 0 ? [] : [boardKey]),
      ...(lastOfItem ? [detailKey, activityKey, lifecycleKey] : []),
    ];
    await Promise.all(
      keys.map((queryKey) => queryClient.invalidateQueries({ queryKey })),
    );
    if (lastOfItem) writes.finish();
    // What a refusal tells the person is read from the item as the other person left it.
    else if (refusedAsStale) await writes.readAgain;
  }
}
