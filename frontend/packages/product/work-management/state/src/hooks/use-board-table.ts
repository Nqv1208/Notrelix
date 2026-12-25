import { useCallback, useEffect, useMemo, useState } from "react";
import {
  findStatusField,
  hasTableColumnPreference,
  serializeSorts,
  tableCustomFields,
  tableSortFromConfig,
  type FieldDefinition,
  type TableColumnPreference,
  type TableDensity,
  type TableSort,
} from "@notrelix/work-management-core";
import { useBoardKanban, type UseBoardKanbanOptions } from "./use-board-kanban";
import { useBoardPreference } from "../queries/use-board-preference";
import { useBoardView } from "./use-board-view";
import {
  changedByNameOf,
  isVersionConflict,
} from "../queries/use-item-conflict";
import { useBoardReadNeed } from "../queries/board-read";

/** Rows of a table group the first read brings and each "Show more" adds (the table surface's own window). */
const TABLE_PAGE_SIZE = 50;

/**
 * The sort the server can order a page of rows by for a table sort: the built-in columns that are a field's
 * value (title, status, due date) and a custom field. Anything else (the item key, the people, the counts)
 * cannot be, and the table reads the whole board to sort it.
 */
function serverSortOf(
  sort: TableSort,
  fields: readonly FieldDefinition[],
  customFieldIds: ReadonlySet<string>,
): string | null {
  const direction = sort.direction;
  const level = (fieldId: string) =>
    `${encodeURIComponent(fieldId)}.${direction}`;
  if (customFieldIds.has(sort.key)) return level(sort.key);
  switch (sort.key) {
    case "title":
      return level("$title");
    case "status": {
      const status = findStatusField(fields);
      return status ? level(status.id) : null;
    }
    case "due": {
      const due = fields.find((field) => field.fieldType === "date");
      return due ? level(due.id) : null;
    }
    default:
      return null;
  }
}

/** The member's columns without what the shared view now says; a change made while the view was being saved stays theirs. */
function withoutSharedColumns(
  own: TableColumnPreference,
  shared: Required<TableColumnPreference>,
): TableColumnPreference {
  const same = (key: keyof TableColumnPreference) =>
    JSON.stringify(own[key]) === JSON.stringify(shared[key]);
  return {
    ...(own.hidden && !same("hidden") ? { hidden: own.hidden } : {}),
    ...(own.order && !same("order") ? { order: own.order } : {}),
    ...(own.widths && !same("widths") ? { widths: own.widths } : {}),
  };
}

/**
 * The table of a board. It reads the board the same way the Kanban does
 * (status or Select lanes with the route filter and search applied, and the
 * writes a lane needs) and adds what is saved with the table view: the sort,
 * the hidden columns, the column widths and the row density.
 *
 * The saved view config is the view's own settings (`GET/PUT /boards/{id}/views`);
 * selection, collapsed groups and "hide finished" are local to the open table.
 *
 * Hidden columns, column order and widths are the member's own: they are kept
 * on the board preference and replace the shared view's for that member alone.
 * `saveColumnsToView` makes them the shared default (an editor's change) and
 * `resetColumns` drops them.
 */
export function useBoardTable(
  boardId: string,
  workspaceId: string,
  options: UseBoardKanbanOptions,
) {
  const lanes = useBoardKanban(boardId, workspaceId, options);
  const {
    viewId,
    viewConfig,
    updateViewConfig,
    isLoading: viewLoading,
  } = useBoardView(boardId, workspaceId);
  const preference = useBoardPreference(boardId, workspaceId, viewId);
  const personal = preference.columns;
  const { changeColumns } = preference;

  // Custom fields shown as columns; the view config's hide, order, width and sort apply to them by field id.
  const customFields = useMemo(
    () => tableCustomFields(lanes.board?.fieldDefinitions ?? []),
    [lanes.board],
  );
  const sort = useMemo<TableSort>(
    () =>
      tableSortFromConfig(
        viewConfig.sortBy,
        new Set(customFields.map((field) => field.id)),
      ),
    [viewConfig.sortBy, customFields],
  );
  // The rows the server pages are ordered by what the table orders them by: the member's own sort levels, else
  // the view's sort. Without a way to say it to the server the table reads the whole board.
  const personalSorts = options.view?.state.sorts;
  const readSort = useMemo(
    () =>
      !lanes.board || viewLoading
        ? "" // the fields or the saved sort are not read yet: nothing to say about the sort
        : personalSorts && personalSorts.length > 0
          ? serializeSorts(personalSorts)
          : serverSortOf(
              sort,
              lanes.board.fieldDefinitions,
              new Set(customFields.map((field) => field.id)),
            ),
    [personalSorts, sort, lanes.board, viewLoading, customFields],
  );
  useBoardReadNeed(boardId, workspaceId, {
    full: readSort === null,
    filter: "",
    sort: readSort ?? "",
    // The table draws a group 50 rows at a time (its "Show more" row), not 10 as a scrolled lane does.
    pageSize: TABLE_PAGE_SIZE,
  });
  const setSort = useCallback(
    (next: TableSort) =>
      updateViewConfig({
        sortBy: [{ fieldId: next.key, direction: next.direction }],
      }),
    [updateViewConfig],
  );

  // Every change is a step from the member's newest columns, not from the ones
  // drawn: a second change before the table is drawn again keeps the first.
  const { hiddenFields: sharedHidden, columnWidths: sharedWidths } = viewConfig;
  const hiddenColumnIds = personal.hidden ?? sharedHidden;
  const setColumnVisible = useCallback(
    (columnId: string, visible: boolean) =>
      changeColumns((current) => {
        const without = (current.hidden ?? sharedHidden).filter(
          (id) => id !== columnId,
        );
        return {
          ...current,
          hidden: visible ? without : [...without, columnId],
        };
      }),
    [changeColumns, sharedHidden],
  );

  const columnOrder = personal.order ?? viewConfig.columnOrder;
  const setColumnOrder = useCallback(
    (next: string[]) =>
      changeColumns((current) => ({ ...current, order: next })),
    [changeColumns],
  );

  const density: TableDensity = viewConfig.density;
  const setDensity = useCallback(
    (next: TableDensity) => updateViewConfig({ density: next }),
    [updateViewConfig],
  );

  // The member's widths replace the shared ones as a whole, so a reset to the
  // design width stays a reset even when the shared view names a width.
  const columnWidths = personal.widths ?? sharedWidths;
  const setColumnWidth = useCallback(
    (columnId: string, width: number) =>
      changeColumns((current) => ({
        ...current,
        widths: {
          ...(current.widths ?? sharedWidths),
          [columnId]: Math.round(width),
        },
      })),
    [changeColumns, sharedWidths],
  );
  const resetColumnWidth = useCallback(
    (columnId: string) =>
      changeColumns((current) => ({
        ...current,
        widths: Object.fromEntries(
          Object.entries(current.widths ?? sharedWidths).filter(
            ([id]) => id !== columnId,
          ),
        ),
      })),
    [changeColumns, sharedWidths],
  );

  const columnsPersonal = hasTableColumnPreference(personal);
  const resetColumns = useCallback(
    () => changeColumns(() => ({})),
    [changeColumns],
  );
  const [savingToView, setSavingToView] = useState(false);
  const [saveToViewFailed, setSaveToViewFailed] = useState(false);
  // Someone else saved the shared view first: saving again overwrites their change.
  // `null`: no conflict; `byName` is who saved first, null when the server named no one.
  const [saveToViewConflict, setSaveToViewConflict] = useState<{
    readonly byName: string | null;
  } | null>(null);
  const [savedToView, setSavedToView] = useState(false);
  useEffect(() => {
    if (!savedToView) return;
    const timer = setTimeout(() => setSavedToView(false), 4000);
    return () => clearTimeout(timer);
  }, [savedToView]);
  // The shared view takes the member's columns first; theirs are dropped only
  // once that write went through, so a refused write loses nothing.
  const saveColumnsToView = useCallback(() => {
    setSavingToView(true);
    setSaveToViewFailed(false);
    setSaveToViewConflict(null);
    setSavedToView(false);
    updateViewConfig(
      {
        hiddenFields: [...hiddenColumnIds],
        columnOrder: [...columnOrder],
        columnWidths,
      },
      {
        onSuccess: () => {
          setSavingToView(false);
          setSavedToView(true);
          changeColumns((current) =>
            withoutSharedColumns(current, {
              hidden: hiddenColumnIds,
              order: columnOrder,
              widths: columnWidths,
            }),
          );
        },
        onError: (error) => {
          setSavingToView(false);
          if (isVersionConflict(error))
            setSaveToViewConflict({ byName: changedByNameOf(error) });
          else setSaveToViewFailed(true);
        },
      },
    );
  }, [
    updateViewConfig,
    changeColumns,
    hiddenColumnIds,
    columnOrder,
    columnWidths,
  ]);

  return {
    ...lanes,
    isLoading: lanes.isLoading || viewLoading,
    customFields,
    sort,
    setSort,
    columnOrder,
    setColumnOrder,
    hiddenColumnIds,
    setColumnVisible,
    density,
    setDensity,
    columnWidths,
    setColumnWidth,
    resetColumnWidth,
    /** The member has columns of their own (hidden, order or widths). */
    columnsPersonal,
    resetColumns,
    saveColumnsToView,
    savingColumnsToView: savingToView,
    saveColumnsToViewFailed: saveToViewFailed,
    saveColumnsToViewConflict: saveToViewConflict !== null,
    saveColumnsToViewConflictBy: saveToViewConflict?.byName ?? null,
    columnsSavedToView: savedToView,
    columnsSaveFailed: preference.columnsFailed,
    retryColumnsSave: preference.retryColumns,
  };
}

export type BoardTable = ReturnType<typeof useBoardTable>;
