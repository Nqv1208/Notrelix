import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import {
  dropUnknownFilterIds,
  useBoardPreference,
  useBoardView,
  type KanbanFilterChoices,
} from "@notrelix/work-management-state";
import {
  effectiveFilter,
  emptyCompoundFilter,
  emptyViewState,
  isViewStateEmpty,
  legacyFacetsToCompound,
  parseCompoundFilter,
  serializeCompoundFilter,
  viewStateFromCriteria,
  viewStateToCriteria,
  type CompoundFilter,
  type FieldDefinition,
  type FieldRef,
  type SavedFilterCriteria,
  type SortLevel,
  type ViewState,
} from "@notrelix/work-management-core";
import { parseKanbanFilter } from "../views/kanban/kanban-filter";
import type { ViewStateControl } from "./view-state-control";

type ParamChange = (
  value: string | undefined,
  options?: { replace?: boolean },
) => void;

export interface UseViewStateOptions {
  boardId: string;
  workspaceId: string;
  /** The route `filter` parameter: a compound (`c2:`) string or an older facet string. */
  routeFilter: string | undefined;
  onRouteFilterChange: ParamChange;
  /** The route `groupBy` parameter (a field id) and its writer; absent for a view without one. */
  routeGroupBy?: string | undefined;
  onRouteGroupByChange?: ((fieldId: string) => void) | undefined;
  /** The board's field definitions; the older facet filter is converted once they are known. */
  fieldDefinitions: readonly FieldDefinition[] | undefined;
  /** What the board has (status options, people, labels): ids an older facet filter names beyond it are dropped. */
  filterChoices?: KanbanFilterChoices | undefined;
}

const SAVE_DELAY_MS = 400;

type ViewStateChange = (current: ViewState) => ViewState;
type CriteriaChange = (saved: SavedFilterCriteria) => SavedFilterCriteria;

/**
 * The member's own state of the open view: the compound filter, up to three
 * sort levels, the grouping and the swimlane field.
 *
 * Sources: the route `filter` and `groupBy` parameters (so a link or reload
 * keeps them), else what the member last saved for this view (BoardPreference
 * criteria, any viewer may). A change updates the screen at once, rewrites the
 * route parameters and saves the criteria after a short pause; a failed save
 * leaves the screen as it is and offers "Thử lại". "Về view chung" clears all
 * of it, including the saved criteria. The shared view is never written.
 *
 * A change made before the saved state was read shows at once and is laid over
 * the saved state when that arrives: a sort picked early keeps the saved filter.
 */
export function useViewState(options: UseViewStateOptions): ViewStateControl {
  const {
    boardId,
    workspaceId,
    routeFilter,
    onRouteFilterChange,
    routeGroupBy,
    onRouteGroupByChange,
    fieldDefinitions,
    filterChoices,
  } = options;
  const { viewId, isLoading: viewsLoading } = useBoardView(
    boardId,
    workspaceId,
  );
  const preference = useBoardPreference(boardId, workspaceId, viewId);
  const personal = useMemo(
    () =>
      preference.criteria ? viewStateFromCriteria(preference.criteria) : null,
    [preference.criteria],
  );
  const loaded = !viewsLoading && !preference.isLoading;
  // Read, or nothing to read. Not the same as `loaded`: a read that failed leaves the saved state unknown.
  const known =
    !viewsLoading &&
    (!preference.persistent || preference.criteria !== undefined);

  // The route filter as a compound filter (an older facet string is converted).
  const routeCompound = useMemo<CompoundFilter | null>(() => {
    if (routeFilter === undefined || routeFilter === "") return null;
    const compound = parseCompoundFilter(routeFilter);
    if (compound) return compound;
    if (!fieldDefinitions) return null;
    const legacy = parseKanbanFilter(routeFilter);
    return legacyFacetsToCompound(
      filterChoices ? dropUnknownFilterIds(legacy, filterChoices) : legacy,
      fieldDefinitions,
    );
  }, [routeFilter, fieldDefinitions, filterChoices]);

  /** The saved state with what the route says laid over it. */
  const withRoute = useCallback(
    (base: ViewState): ViewState => {
      const group = routeGroupBy
        ? {
            fieldId: routeGroupBy,
            ...(base.group?.fieldId === routeGroupBy && base.group.bucket
              ? { bucket: base.group.bucket }
              : {}),
          }
        : base.group;
      return {
        filter:
          routeCompound ?? (routeFilter ? emptyCompoundFilter() : base.filter),
        sorts: base.sorts,
        ...(group ? { group } : {}),
        ...(base.lane ? { lane: base.lane } : {}),
      };
    },
    [routeCompound, routeFilter, routeGroupBy],
  );

  const [local, setLocal] = useState<ViewState | null>(null);
  // What the member changed before the saved state was known, in order.
  const [early, setEarly] = useState<readonly ViewStateChange[]>([]);

  const state = useMemo<ViewState>(
    () =>
      local ??
      early.reduce(
        (current, change) => change(current),
        withRoute(personal ?? emptyViewState()),
      ),
    [early, local, personal, withRoute],
  );

  // An older facet string in the route is rewritten once to its compound form.
  useEffect(() => {
    if (!routeFilter || parseCompoundFilter(routeFilter) || !routeCompound)
      return;
    onRouteFilterChange(serializeCompoundFilter(routeCompound) || undefined, {
      replace: true,
    });
  }, [routeFilter, routeCompound, onRouteFilterChange]);

  const timer = useRef<number | null>(null);
  const pending = useRef<CriteriaChange | null>(null);
  const { changeCriteria } = preference;
  const flush = useCallback(() => {
    if (timer.current !== null) window.clearTimeout(timer.current);
    timer.current = null;
    // Which view the change belongs to is not known yet: it is sent once the views were read.
    if (viewsLoading) return;
    const next = pending.current;
    pending.current = null;
    if (next) changeCriteria(next);
  }, [changeCriteria, viewsLoading]);
  useEffect(() => {
    if (pending.current && timer.current === null) flush();
    return flush;
  }, [flush]);

  const commit = useCallback(
    (change: ViewStateChange) => {
      const next = change(state);
      onRouteFilterChange(serializeCompoundFilter(next.filter) || undefined);
      if (onRouteGroupByChange && next.group?.fieldId !== state.group?.fieldId)
        onRouteGroupByChange(next.group?.fieldId ?? "");
      if (known || local) {
        setLocal(next);
        pending.current = () => viewStateToCriteria(next, { withSort: true });
      } else {
        setEarly((changes) => [...changes, change]);
        const before = pending.current;
        pending.current = (saved) =>
          viewStateToCriteria(
            change(
              before
                ? viewStateFromCriteria(before(saved))
                : withRoute(viewStateFromCriteria(saved)),
            ),
            { withSort: true },
          );
      }
      if (timer.current !== null) window.clearTimeout(timer.current);
      timer.current = window.setTimeout(flush, SAVE_DELAY_MS);
    },
    [
      flush,
      known,
      local,
      onRouteFilterChange,
      onRouteGroupByChange,
      state,
      withRoute,
    ],
  );

  const setFilter = useCallback(
    (filter: CompoundFilter) => commit((current) => ({ ...current, filter })),
    [commit],
  );
  const setSorts = useCallback(
    (sorts: SortLevel[]) => commit((current) => ({ ...current, sorts })),
    [commit],
  );
  const setGroup = useCallback(
    (group: FieldRef | undefined) =>
      commit(({ group: _old, ...rest }) => (group ? { ...rest, group } : rest)),
    [commit],
  );
  const setLane = useCallback(
    (lane: FieldRef | undefined) =>
      commit(({ lane: _old, ...rest }) => (lane ? { ...rest, lane } : rest)),
    [commit],
  );
  /** Puts a saved filter on the bar: its filter, grouping and swimlane; the member's own sort stays. */
  const applyCriteria = useCallback(
    (criteria: SavedFilterCriteria) => {
      const next = viewStateFromCriteria(criteria);
      const legacy =
        criteria.filter && !parseCompoundFilter(criteria.filter)
          ? fieldDefinitions
            ? legacyFacetsToCompound(
                parseKanbanFilter(criteria.filter),
                fieldDefinitions,
              )
            : emptyCompoundFilter()
          : next.filter;
      commit((current) => ({
        filter: legacy,
        sorts: current.sorts,
        ...(next.group ? { group: next.group } : {}),
        ...(next.lane ? { lane: next.lane } : {}),
      }));
    },
    [commit, fieldDefinitions],
  );
  const reset = useCallback(() => {
    commit(emptyViewState);
    flush();
  }, [commit, flush]);

  const applied = useMemo<ViewState>(
    () => ({ ...state, filter: effectiveFilter(state.filter) }),
    [state],
  );

  return {
    /** The state with every condition, also incomplete rows (what the builder edits). */
    state,
    /** The state that applies: incomplete or invalid conditions left out. */
    applied,
    /** True once the saved criteria were read (or there is no saved view to read them from). */
    loaded,
    /** The member has a view of their own: any filter, sort, grouping or swimlane. */
    personal: !isViewStateEmpty(state),
    restored:
      loaded &&
      local === null &&
      early.length === 0 &&
      routeFilter === undefined &&
      personal !== null &&
      !isViewStateEmpty(personal),
    setFilter,
    setSorts,
    setGroup,
    setLane,
    applyCriteria,
    reset,
    persistent: preference.persistent,
    saveFailed: preference.saveFailed,
    retrySave: preference.retry,
  };
}

export type { ViewStateControl };
