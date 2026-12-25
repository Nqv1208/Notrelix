import type { QueryClient } from "@tanstack/react-query";

/** One place in the lines of the rows a write changes. */
export interface WriteTurn {
  /** Settles when every earlier write to one of these rows is answered. */
  readonly ready: Promise<void>;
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
  readonly ended: Promise<void>;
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
  let release: () => void = () => undefined;
  const mine: Place = {
    ended: new Promise((resolve) => (release = resolve)),
    versions: new Map(),
  };
  const earlier = new Map<string, Place>();
  for (const row of new Set(rows)) {
    const before = lines.get(row);
    if (before) earlier.set(row, before);
    lines.set(row, mine);
  }
  return {
    ready: Promise.all([...earlier.values()].map((place) => place.ended)).then(
      () => undefined,
    ),
    versionOf: (row, seen) => {
      const version = earlier.get(row)?.versions.get(row) ?? seen;
      // What the row keeps when this write is refused or fails.
      mine.versions.set(row, version);
      return version;
    },
    left: (row, version) => void mine.versions.set(row, version),
    end: () => {
      for (const row of rows) if (lines.get(row) === mine) lines.delete(row);
      release();
    },
  };
}
