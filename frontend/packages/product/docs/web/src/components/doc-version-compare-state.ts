import type { VersionComparison } from "@notrelix/docs-core";
import type { DocVersionView } from "./doc-page-models";
import type { DocVersionsCompareState } from "./doc-page-screen-surface";

/** What the viewer chose in the history panel's Compare mode (UC-DCT-J07). */
export interface VersionCompareChoice {
  readonly on: boolean;
  readonly picked: readonly string[];
  readonly showing: boolean;
  readonly changesOnly: boolean;
}

export const NO_COMPARE: VersionCompareChoice = {
  on: false,
  picked: [],
  showing: false,
  changesOnly: false,
};

/** The panel state the choice lives in: the entry the page shows and the comparison. */
export interface VersionsPanelState {
  readonly selectedId: string | null;
  readonly namedOnly: boolean;
  readonly compare: VersionCompareChoice;
}

/** One entry's read, as the snapshot query answers it. */
export interface SnapshotRead {
  readonly isError: boolean;
  readonly isPending: boolean;
  readonly refetch: () => unknown;
}

/**
 * Picking an entry toggles it (at most two). The first pick opens that entry
 * read-only, as a plain click does outside Compare mode; any change of the
 * picks leaves the comparison so the viewer starts it again.
 */
export function pickVersion(
  state: VersionsPanelState,
  id: string,
): VersionsPanelState {
  const was = state.compare.picked;
  const picked = was.includes(id)
    ? was.filter((entry) => entry !== id)
    : was.length >= 2
      ? was
      : [...was, id];
  return {
    ...state,
    selectedId: picked.length === 1 ? picked[0]! : null,
    compare: { ...state.compare, picked, showing: false },
  };
}

/** Compare mode on keeps the entry the page shows as the first pick; off clears it all. */
export function toggleCompare(state: VersionsPanelState): VersionsPanelState {
  if (state.compare.on)
    return { ...state, selectedId: null, compare: NO_COMPARE };
  return {
    ...state,
    compare: {
      ...NO_COMPARE,
      on: true,
      picked: state.selectedId ? [state.selectedId] : [],
    },
  };
}

export function compareStateFor({
  choice,
  picked,
  list,
  older,
  newer,
  comparison,
  update,
}: {
  choice: VersionCompareChoice;
  /** The picks, the older entry first. */
  picked: readonly string[];
  list: readonly DocVersionView[];
  older: SnapshotRead;
  newer: SnapshotRead;
  comparison: VersionComparison | null;
  update: (next: (state: VersionsPanelState) => VersionsPanelState) => void;
}): DocVersionsCompareState {
  const entry = (id: string | undefined) =>
    id ? list.find((candidate) => candidate.id === id) : undefined;
  const olderView = entry(picked[0]);
  const newerView = entry(picked[1]);
  const failed = older.isError ? olderView : newer.isError ? newerView : null;
  const leave = (state: VersionsPanelState): VersionsPanelState => ({
    ...state,
    selectedId: null,
    compare: NO_COMPARE,
  });
  return {
    on: choice.on,
    picked: choice.picked,
    showing: choice.showing && picked.length === 2,
    ...(olderView ? { older: olderView } : {}),
    ...(newerView ? { newer: newerView } : {}),
    status: failed
      ? "error"
      : older.isPending || newer.isPending
        ? "loading"
        : "ready",
    ...(failed ? { failedNumber: failed.number } : {}),
    comparison,
    changesOnly: choice.changesOnly,
    onToggle: () => update(toggleCompare),
    onPick: (id) => update((state) => pickVersion(state, id)),
    onStart: () =>
      update((state) =>
        state.compare.picked.length === 2
          ? {
              ...state,
              selectedId: null,
              compare: { ...state.compare, showing: true },
            }
          : state,
      ),
    onCancel: () => update(leave),
    onClose: () => update(leave),
    onRetry: () => {
      if (older.isError) void older.refetch();
      if (newer.isError) void newer.refetch();
    },
    onChangesOnlyChange: (changesOnly) =>
      update((state) => ({
        ...state,
        compare: { ...state.compare, changesOnly },
      })),
  };
}
