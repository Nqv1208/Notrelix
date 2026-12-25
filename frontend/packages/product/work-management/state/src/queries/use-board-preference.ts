import { useCallback, useMemo, useRef, useState } from "react";
import {
  hashKey,
  useMutation,
  useQuery,
  useQueryClient,
  type QueryKey,
} from "@tanstack/react-query";
import {
  serializeSavedFilterCriteria,
  serializeTableColumnPreference,
  type SavedFilterCriteria,
  type TableColumnPreference,
} from "@notrelix/work-management-core";
import type { BoardPreferenceState } from "../api/board-preference.api";
import { useWorkManagementServices } from "../services";
import { wmQueryKeys } from "./keys";

/** One step from the newest value to the next; never a finished value built from what the screen last drew. */
export type PreferenceChange<T> = (current: T) => T;

/** The view a change belongs to: it stays that view's, also when another tab is open by the time it is sent. */
interface PreferenceTarget {
  readonly boardId: string;
  readonly viewId: string;
  readonly queryKey: QueryKey;
}

interface UnsavedChange<T> {
  readonly view: string;
  readonly change: PreferenceChange<T>;
}

/**
 * One part of the member's state of a view (the criteria, or the table
 * columns) with the changes the server does not hold yet.
 *
 * The changes are kept in the order they were made and are applied to the
 * newest value there is, both for the screen and for a write. So two quick
 * changes both stay, a change made before the saved state was read lands on
 * top of it, and a write after a failed one carries the failed change too.
 * A change leaves the list only when a write that contains it went through.
 * A waiting write takes the whole list when its turn comes, so the ones behind
 * it find nothing left to send.
 */
function usePreferencePart<K extends keyof BoardPreferenceState>(
  part: K,
  boardId: string,
  target: PreferenceTarget | null,
  localKey: QueryKey,
  write: (
    target: PreferenceTarget,
    value: BoardPreferenceState[K],
  ) => Promise<void>,
) {
  type Value = BoardPreferenceState[K];
  const queryClient = useQueryClient();
  const { boardPreferences } = useWorkManagementServices();
  const [unsaved, setUnsaved] = useState<readonly UnsavedChange<Value>[]>([]);
  // The same list, up to date before the screen is drawn again.
  const latest = useRef(unsaved);
  const [failedView, setFailedView] = useState<string | null>(null);

  const keep = (next: readonly UnsavedChange<Value>[]) => {
    latest.current = next;
    setUnsaved(next);
  };

  const mutation = useMutation({
    // One write at a time: two on their way together could be stored the other way round, and the older one
    // would win unseen. The scope names the board, not the view: an open tab may change while a write waits.
    scope: { id: `board-preference:${boardId}:${part}` },
    mutationFn: async (to: PreferenceTarget) => {
      const { queryKey } = to;
      const view = hashKey(queryKey);
      // What the server holds comes first: writing before it was read would replace it.
      await queryClient.ensureQueryData<BoardPreferenceState>({
        queryKey,
        queryFn: () => boardPreferences.get(to.boardId, to.viewId),
      });
      const store = async (next: (current: Value) => Value) => {
        // A read still on its way answers what was there before this change.
        await queryClient.cancelQueries({ queryKey, exact: true });
        queryClient.setQueryData<BoardPreferenceState>(
          queryKey,
          (state) => state && { ...state, [part]: next(state[part]) },
        );
      };
      await store((current) => applyChanges(latest.current, view, current));
      const sent = latest.current.filter((entry) => entry.view === view);
      const state = queryClient.getQueryData<BoardPreferenceState>(queryKey);
      if (sent.length === 0 || !state) return;
      const value = state[part];
      await write(to, value);
      keep(latest.current.filter((entry) => !sent.includes(entry)));
      await store(() => applyChanges(latest.current, view, value));
      if (!latest.current.some((entry) => entry.view === view))
        setFailedView((failed) => (failed === view ? null : failed));
    },
    // No silent revert: the member keeps what they see and gets "Thử lại". The
    // cached copy is only marked stale, so a screen opened later reads the server's.
    onError: (_error, to) => {
      setFailedView(hashKey(to.queryKey));
      void queryClient.invalidateQueries({
        queryKey: to.queryKey,
        exact: true,
        refetchType: "none",
      });
    },
  });
  const { mutate } = mutation;

  const change = useCallback(
    (next: PreferenceChange<Value>) => {
      if (!target) {
        // shortcut: a board with no saved view has no server row to hold the member's state (a preference
        // belongs to a view), so it stays in the query cache while the board is open; upgrade: a view made on demand.
        queryClient.setQueryData<BoardPreferenceState>(localKey, (state) => {
          const current = state ?? { criteria: {}, columns: {} };
          return { ...current, [part]: next(current[part]) };
        });
        return;
      }
      setFailedView(null);
      keep([
        ...latest.current,
        { view: hashKey(target.queryKey), change: next },
      ]);
      mutate(target);
    },
    [localKey, mutate, part, queryClient, target],
  );
  const retry = useCallback(() => {
    if (!target) return;
    setFailedView(null);
    mutate(target);
  }, [mutate, target]);

  const view = target ? hashKey(target.queryKey) : null;
  return {
    unsaved,
    view,
    change,
    retry,
    saving: mutation.isPending,
    // A newer write on its way carries the failed change too, so its answer decides.
    failed: view !== null && failedView === view && !mutation.isPending,
  };
}

function applyChanges<T>(
  unsaved: readonly UnsavedChange<T>[],
  view: string | null,
  value: T,
): T {
  return unsaved.reduce(
    (current, entry) => (entry.view === view ? entry.change(current) : current),
    value,
  );
}

const NO_COLUMNS: TableColumnPreference = {};

/**
 * The signed-in member's personal state of one view: filter, sort, grouping
 * and swimlane as saved criteria, and the table's hidden columns, order and
 * widths. Any board viewer may read and write it: it is theirs alone and never
 * changes the shared view. `viewId` is absent while the board has no saved
 * view of the open layout: the state then lives on screen only.
 */
export function useBoardPreference(
  boardId: string,
  workspaceId: string,
  viewId: string | undefined,
) {
  const { boardPreferences } = useWorkManagementServices();
  const enabled = Boolean(boardId && workspaceId && viewId);
  const queryKey = useMemo(
    () => wmQueryKeys.boardPreference(workspaceId, boardId, viewId ?? "none"),
    [workspaceId, boardId, viewId],
  );
  const query = useQuery<BoardPreferenceState>({
    queryKey,
    queryFn: () => boardPreferences.get(boardId, viewId!),
    enabled,
    staleTime: 60_000,
  });
  const target = useMemo<PreferenceTarget | null>(
    () => (enabled ? { boardId, viewId: viewId!, queryKey } : null),
    [enabled, boardId, viewId, queryKey],
  );

  const criteria = usePreferencePart(
    "criteria",
    boardId,
    target,
    queryKey,
    (to, value: SavedFilterCriteria) =>
      boardPreferences.saveCriteria(
        to.boardId,
        to.viewId,
        Object.keys(value).length === 0
          ? ""
          : serializeSavedFilterCriteria(value),
      ),
  );
  // The member's columns: written on their own so a failed column save never
  // shows as a failed filter save.
  const columns = usePreferencePart(
    "columns",
    boardId,
    target,
    queryKey,
    (to, value) =>
      boardPreferences.saveColumns(
        to.boardId,
        to.viewId,
        serializeTableColumnPreference(value),
      ),
  );

  const saved = query.data;
  return {
    /** The member's criteria; `undefined` until read (or when there is no saved view to hold them). */
    criteria: useMemo(
      () =>
        saved && applyChanges(criteria.unsaved, criteria.view, saved.criteria),
      [saved, criteria.unsaved, criteria.view],
    ),
    isLoading: enabled && query.isLoading,
    persistent: enabled,
    changeCriteria: criteria.change,
    saving: criteria.saving,
    saveFailed: criteria.failed,
    retry: criteria.retry,
    /** The member's own table columns; empty when they have none. */
    columns: useMemo(
      () =>
        applyChanges(
          columns.unsaved,
          columns.view,
          saved?.columns ?? NO_COLUMNS,
        ),
      [saved, columns.unsaved, columns.view],
    ),
    changeColumns: columns.change,
    columnsSaving: columns.saving,
    columnsFailed: columns.failed,
    retryColumns: columns.retry,
  };
}
