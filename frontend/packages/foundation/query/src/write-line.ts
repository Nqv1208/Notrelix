import type { QueryClient } from "@tanstack/react-query";

/**
 * How long the line waits for the answer to a write. The client sets no limit
 * on a request, so on a connection that is lost without an error the answer may
 * take minutes or never come.
 */
export const WRITE_ANSWER_LIMIT_MS = 30_000;

/** A write had no answer within the limit. The server may have made it or not. */
export class WriteUnansweredError extends Error {
  /** To the person this is a lost connection, as the API client names one. */
  readonly kind = "network";
  constructor() {
    super("The server did not answer the write in time.");
    this.name = "WriteUnansweredError";
  }
}

/** One place in the lines of the rows a write changes. */
export interface WriteTurn {
  /**
   * Settles when every earlier write to one of these rows is answered, or has
   * been out for `WRITE_ANSWER_LIMIT_MS` without an answer. The version to name
   * is then still the old one: when the earlier write arrived after all, the
   * server refuses this one, and the other way round.
   */
  readonly ready: Promise<void>;
  /**
   * The answer to this write's request; rejects with `WriteUnansweredError` when
   * the line stops waiting for it, so that a write the person made is never left
   * on the screen as saved without a word.
   */
  answer<T>(request: Promise<T>): Promise<T>;
  /**
   * The version to name for a row that the screen showed as `seen`. When an
   * earlier write to the row was still waiting as this one was made, it is the
   * version that one left behind. The server still refuses the write when
   * someone else changed the row in between.
   */
  versionOf(row: string, seen: number): number;
  /** The row has this version now: the server answered it, or the write was based on it and changed nothing. */
  left(row: string, version: number): void;
  /** Lets the next write go. Call it once, also after a failure. */
  end(): void;
}

interface Place {
  /** Settles when the write ended or ran out of time. */
  readonly passed: Promise<void>;
  readonly versions: Map<string, number>;
}

/** The last place in the line of each row; a row with no waiting write has none. */
const linesByClient = new WeakMap<QueryClient, Map<string, Place>>();

/**
 * Joins the line of each row this write changes. Writes to the same row reach
 * the server one after another, in the order they were made; writes to other
 * rows do not wait. Call it in the same tick as the change.
 *
 * Not a mutation `scope`: a write that waits in a scope goes on only while the
 * tab is visible, so a change made just before the tab was hidden would be lost
 * when it is closed.
 */
export function takeWriteTurn(
  queryClient: QueryClient,
  rows: readonly string[],
): WriteTurn {
  const lines = linesByClient.get(queryClient) ?? new Map<string, Place>();
  linesByClient.set(queryClient, lines);
  let pass: () => void = () => undefined;
  const mine: Place = {
    passed: new Promise((resolve) => (pass = resolve)),
    versions: new Map(),
  };
  const earlier = new Map<string, Place>();
  for (const row of new Set(rows)) {
    const before = lines.get(row);
    if (before) earlier.set(row, before);
    lines.set(row, mine);
  }
  const ready = Promise.all(
    [...earlier.values()].map((place) => place.passed),
  ).then(() => undefined);
  // The time counts from when this write may go, not from when it was made: a
  // write that waited has its own time, and the one after it waits only for it.
  let ended = false;
  let limit: ReturnType<typeof setTimeout> | undefined;
  let giveUp: (error: WriteUnansweredError) => void = () => undefined;
  const unanswered = new Promise<never>((_, reject) => (giveUp = reject));
  unanswered.catch(() => undefined);
  void ready.then(() => {
    if (ended) return;
    limit = setTimeout(() => {
      giveUp(new WriteUnansweredError());
      pass();
    }, WRITE_ANSWER_LIMIT_MS);
  });
  return {
    ready,
    answer: (request) => Promise.race([request, unanswered]),
    versionOf: (row, seen) => {
      const version = earlier.get(row)?.versions.get(row) ?? seen;
      // What the row keeps when this write is refused or fails.
      mine.versions.set(row, version);
      return version;
    },
    left: (row, version) => void mine.versions.set(row, version),
    end: () => {
      ended = true;
      clearTimeout(limit);
      for (const row of rows) if (lines.get(row) === mine) lines.delete(row);
      pass();
    },
  };
}
