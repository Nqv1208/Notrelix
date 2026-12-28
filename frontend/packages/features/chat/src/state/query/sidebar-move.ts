import {
  hashKey,
  type QueryClient,
  type QueryKey,
} from "@tanstack/react-query";
import { takeWriteTurn } from "@notrelix/query";
import {
  inSidebarOrder,
  type SidebarPlace,
} from "../../core/model/sidebar-order-model";

interface SidebarRow extends SidebarPlace {
  readonly id: string;
  readonly version: number;
}

export interface SidebarMove<TRow extends SidebarRow, TResult> {
  readonly queryKey: QueryKey;
  /** The rows the move writes, each with the version the screen showed. */
  readonly rows: readonly { readonly id: string; readonly seen: number }[];
  /** The list with the move made; a row it changes gets the version the server gives it. */
  readonly draw: (list: readonly TRow[]) => TRow[];
  /**
   * Sends the move. `versionOf` is the version to name for a row; `answered`
   * hears a row's new version when the server tells it (else the drawn one counts).
   */
  readonly send: (
    versionOf: (id: string) => number,
    answered: (id: string, version: number) => void,
  ) => Promise<TResult>;
}

/** A move that is not answered yet. */
interface WaitingMove {
  /** Draws the move and keeps the rows it changes as they were. */
  readonly draw: () => void;
  /** Puts those rows back. */
  readonly undraw: () => void;
}

const waitingByClient = new WeakMap<QueryClient, Map<string, WaitingMove[]>>();

function waitingMoves(queryClient: QueryClient, list: string): WaitingMove[] {
  const lists =
    waitingByClient.get(queryClient) ?? new Map<string, WaitingMove[]>();
  waitingByClient.set(queryClient, lists);
  const waiting = lists.get(list) ?? [];
  lists.set(list, waiting);
  return waiting;
}

/**
 * One optimistic move in the sidebar (channels or categories). Moves of the
 * same row reach the server one after another, each with the version the one
 * before it left, so a quick second move is not refused as if someone else had
 * made the first. Moves of different rows do not wait for each other. When
 * someone else did change a row, the move is refused and the refusal rethrown.
 *
 * A failure puts only the rows of this move back and keeps the person's later
 * moves on the screen. The list is read again when its last move settles.
 */
export async function runSidebarMove<TRow extends SidebarRow, TResult>(
  queryClient: QueryClient,
  { queryKey, rows, draw, send }: SidebarMove<TRow, TResult>,
): Promise<TResult> {
  const list = hashKey(queryKey);
  const lineOf = (id: string) => JSON.stringify([list, id]);
  const turn = takeWriteTurn(
    queryClient,
    rows.map((row) => lineOf(row.id)),
  );
  const ids = new Set(rows.map((row) => row.id));
  let before = new Map<string, TRow>();
  let steps = new Map<string, number>();
  const mine: WaitingMove = {
    draw: () => {
      const current = queryClient.getQueryData<TRow[]>(queryKey);
      if (!current) return;
      const drawn = draw(current);
      before = new Map(
        current.filter((row) => ids.has(row.id)).map((row) => [row.id, row]),
      );
      steps = new Map(
        drawn
          .filter((row) => ids.has(row.id))
          .map((row) => [row.id, row.version - before.get(row.id)!.version]),
      );
      queryClient.setQueryData<TRow[]>(queryKey, drawn);
    },
    undraw: () => {
      if (before.size === 0) return;
      queryClient.setQueryData<TRow[]>(queryKey, (current) =>
        current
          ? inSidebarOrder(current.map((row) => before.get(row.id) ?? row))
          : current,
      );
    },
  };
  const waiting = waitingMoves(queryClient, list);
  waiting.push(mine);
  try {
    await queryClient.cancelQueries({ queryKey, exact: true });
    mine.draw();
    await turn.ready;
    const named = new Map(
      rows.map((row) => [row.id, turn.versionOf(lineOf(row.id), row.seen)]),
    );
    const answered = new Set<string>();
    const result = await turn.answer(
      send(
        (id) => named.get(id)!,
        (id, version) => {
          answered.add(id);
          turn.left(lineOf(id), version);
        },
      ),
    );
    for (const [id, version] of named)
      if (!answered.has(id))
        turn.left(lineOf(id), version + (steps.get(id) ?? 0));
    return result;
  } catch (error) {
    // The later moves come off as well and are drawn again on what is left.
    const later = waiting.slice(waiting.indexOf(mine) + 1);
    for (const move of [...later].reverse()) move.undraw();
    mine.undraw();
    for (const move of later) move.draw();
    throw error;
  } finally {
    waiting.splice(waiting.indexOf(mine), 1);
    turn.end();
    if (waiting.length === 0) void queryClient.invalidateQueries({ queryKey });
  }
}
