interface WithId {
  readonly id: string;
}

/** Where one entry stands in the older and in the newer list. */
export interface PairedPlace {
  readonly older: number;
  readonly newer: number;
}

/** Indexes of a longest strictly increasing subsequence of `values`. */
function longestIncreasing(values: readonly number[]): number[] {
  const tails: number[] = [];
  const previous = new Array<number>(values.length).fill(-1);
  for (let i = 0; i < values.length; i += 1) {
    let lo = 0;
    let hi = tails.length;
    while (lo < hi) {
      const mid = (lo + hi) >> 1;
      if (values[tails[mid]!]! < values[i]!) lo = mid + 1;
      else hi = mid;
    }
    if (lo > 0) previous[i] = tails[lo - 1]!;
    tails[lo] = i;
  }
  const out: number[] = [];
  for (let k = tails.length ? tails[tails.length - 1]! : -1; k >= 0;) {
    out.push(k);
    k = previous[k]!;
  }
  return out.reverse();
}

/**
 * The entries that both lists hold, paired by id and kept in order on both sides: an entry that moved is left out, so
 * it reads as removed and added. Reads every id once, because a page can hold thousands of blocks.
 */
export function pairedInOrder(
  older: readonly WithId[],
  newer: readonly WithId[],
): PairedPlace[] {
  const olderIndex = new Map(older.map((entry, index) => [entry.id, index]));
  const shared = newer.flatMap((entry, index) => {
    const at = olderIndex.get(entry.id);
    return at === undefined ? [] : [{ newer: index, older: at }];
  });
  return longestIncreasing(shared.map((pair) => pair.older)).map(
    (k) => shared[k]!,
  );
}
