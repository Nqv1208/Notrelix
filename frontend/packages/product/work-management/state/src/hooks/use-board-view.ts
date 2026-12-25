import {
  createContext,
  createElement,
  useCallback,
  useContext,
  useMemo,
  useRef,
  type ReactNode,
} from "react";
import {
  hashKey,
  useMutation,
  useQuery,
  useQueryClient,
  type QueryClient,
} from "@tanstack/react-query";
import { wmQueryKeys } from "../queries/keys";
import { defaultTableViewConfig } from "../api/board.api";
import type {
  SavedBoardView,
  ViewConfig,
  ViewMode,
} from "@notrelix/work-management-core";
import { useWorkManagementServices } from "../services";

/** Which saved view of the board the screen shows. */
export interface BoardViewSelection {
  /** The saved view picked in the tabs; absent: the first one of `mode`, else the default. */
  readonly viewId?: string | undefined;
  /** The layout the screen shows. */
  readonly mode?: ViewMode | undefined;
}

const BoardViewSelectionContext = createContext<BoardViewSelection>({});

/** Gives the board's screens the saved view they read and write. */
export function BoardViewSelectionProvider({
  viewId,
  mode,
  children,
}: BoardViewSelection & { readonly children: ReactNode }) {
  const value = useMemo(() => ({ viewId, mode }), [viewId, mode]);
  return createElement(BoardViewSelectionContext.Provider, { value }, children);
}

/** The view the surrounding board screen shows (what the tabs picked). */
export function useBoardViewSelection(): BoardViewSelection {
  return useContext(BoardViewSelectionContext);
}

/** The saved view a selection names (see `BoardViewSelection`). */
export function pickSavedView(
  views: readonly SavedBoardView[],
  selection: BoardViewSelection,
): SavedBoardView | undefined {
  const byId = selection.viewId
    ? views.find((view) => view.id === selection.viewId)
    : undefined;
  if (byId) return byId;
  if (selection.mode)
    return views.find((view) => view.viewMode === selection.mode);
  return views[0];
}

const LAYOUT_NAME: Record<ViewMode, string> = {
  table: "Table",
  kanban: "Kanban",
  calendar: "Calendar",
  timeline: "Timeline",
};

/** Thrown before sending when the saved-view list carries no version for the view. */
export class UnknownViewVersionError extends Error {
  constructor(viewId: string) {
    super(`The version of view ${viewId} is unknown; reload the views.`);
    this.name = "UnknownViewVersionError";
  }
}

/**
 * A change to a view's settings: the settings that change, or a function of the newest settings when the new
 * value is built from the old one (a list with one entry more).
 */
export type ViewConfigChange =
  Partial<ViewConfig> | ((current: ViewConfig) => Partial<ViewConfig>);

interface ViewConfigInput {
  readonly viewId: string;
  readonly change: ViewConfigChange;
}

interface ViewConfigWrite extends ViewConfigInput {
  readonly turn: Turn;
}

/** A place in the line of a board's settings writes. */
interface Turn {
  /** Resolves when every write before this one has ended. */
  readonly ready: Promise<void>;
  /** Lets the next write go. */
  readonly end: () => void;
}

/** The end of each board's line; every screen of one client stands in the same line. */
const configLines = new WeakMap<QueryClient, Map<string, Promise<void>>>();

/**
 * Not a mutation `scope`: a write that waits in a scope goes on only while the tab is visible, so a change made
 * just before the tab was hidden would be lost when it is closed.
 */
function takeTurn(client: QueryClient, line: string): Turn {
  const lines = configLines.get(client) ?? new Map<string, Promise<void>>();
  configLines.set(client, lines);
  const ready = lines.get(line) ?? Promise.resolve();
  let end: () => void = () => undefined;
  lines.set(line, new Promise((resolve) => (end = resolve)));
  return { ready, end };
}

const applyViewConfigChange = (
  config: ViewConfig,
  change: ViewConfigChange,
): ViewConfig => ({
  ...config,
  ...(typeof change === "function" ? change(config) : change),
});

/** The saved views of a board and the writes that change them. */
export function useSavedViews(
  boardId: string,
  workspaceId?: string,
  options: { readonly withArchived?: boolean } = {},
) {
  const queryClient = useQueryClient();
  const { boards } = useWorkManagementServices();
  const queryKey = wmQueryKeys.view(workspaceId ?? "workspace", boardId);
  const refresh = () => queryClient.invalidateQueries({ queryKey });
  // The version the list last read: every write on a view names it.
  const versionOf = (viewId: string): number => {
    const version = queryClient
      .getQueryData<SavedBoardView[]>(queryKey)
      ?.find((view) => view.id === viewId)?.version;
    if (!version) throw new UnknownViewVersionError(viewId);
    return version;
  };

  const query = useQuery({
    queryKey,
    queryFn: () => boards.listSavedViews(boardId),
    enabled: Boolean(boardId),
    staleTime: 30_000,
  });

  const create = useMutation({
    mutationFn: (input: {
      name?: string;
      viewMode: ViewMode;
      viewConfig?: ViewConfig;
      visibility?: "board" | "me";
    }) =>
      boards.createSavedView(boardId, {
        name: input.name ?? LAYOUT_NAME[input.viewMode],
        viewMode: input.viewMode,
        viewConfig: input.viewConfig ?? defaultTableViewConfig,
        visibility: input.visibility ?? "board",
      }),
    onSuccess: (created) => {
      // The new view is the screen's right away: a second change must save to
      // it, not make another.
      queryClient.setQueryData<SavedBoardView[]>(queryKey, (views) =>
        views?.some((view) => view.id === created.id)
          ? views
          : [...(views ?? []), created],
      );
    },
    onSettled: refresh,
  });
  const rename = useMutation({
    mutationFn: (input: { viewId: string; name: string }) =>
      boards.renameSavedView(
        boardId,
        input.viewId,
        input.name,
        versionOf(input.viewId),
      ),
    onSettled: refresh,
  });
  const setVisibility = useMutation({
    mutationFn: (input: { viewId: string; visibility: "board" | "me" }) =>
      boards.setSavedViewVisibility(
        boardId,
        input.viewId,
        input.visibility,
        versionOf(input.viewId),
      ),
    onSettled: refresh,
  });
  const setDefault = useMutation({
    mutationFn: (viewId: string) =>
      boards.setDefaultSavedView(boardId, viewId, versionOf(viewId)),
    onSettled: refresh,
  });
  const remove = useMutation({
    mutationFn: (
      input: string | { viewId: string; newDefaultViewId?: string },
    ) => {
      const { viewId, newDefaultViewId } =
        typeof input === "string"
          ? { viewId: input, newDefaultViewId: undefined }
          : input;
      return boards.deleteSavedView(
        boardId,
        viewId,
        versionOf(viewId),
        newDefaultViewId,
      );
    },
    onSettled: refresh,
  });
  // The default view cannot leave the strip without a next one: the server takes `newDefaultViewId`, else the oldest shared view.
  const archive = useMutation({
    mutationFn: (input: { viewId: string; newDefaultViewId?: string }) =>
      boards.archiveSavedView(
        boardId,
        input.viewId,
        versionOf(input.viewId),
        input.newDefaultViewId,
      ),
    onSettled: refresh,
  });
  // The archived views sit under the same key, so every write above refreshes them too.
  const archivedQuery = useQuery({
    queryKey: [...queryKey, "archived"],
    queryFn: () => boards.listSavedViews(boardId, true),
    enabled: Boolean(boardId) && options.withArchived === true,
    staleTime: 30_000,
  });
  const unarchive = useMutation({
    mutationFn: (viewId: string) => {
      const version = archivedQuery.data?.find(
        (view) => view.id === viewId,
      )?.version;
      if (!version) throw new UnknownViewVersionError(viewId);
      return boards.unarchiveSavedView(boardId, viewId, version);
    },
    onSettled: refresh,
  });
  // One write of a view's settings at a time, in the order they were made: each names the version the one
  // before it made, and carries its change on the newest settings, never the settings as last drawn.
  const configKey = [...queryKey, "config"];
  const configLine = hashKey(configKey);
  const setConfig = (viewId: string, change: ViewConfigChange) =>
    queryClient.setQueryData<SavedBoardView[]>(queryKey, (views) =>
      views?.map((view) =>
        view.id === viewId
          ? {
              ...view,
              viewConfig: applyViewConfigChange(view.viewConfig, change),
            }
          : view,
      ),
    );
  const { mutateAsync: writeConfig, isPending: configPending } = useMutation({
    mutationKey: configKey,
    mutationFn: async (input: ViewConfigWrite) => {
      await input.turn.ready;
      // Again on what is newest: the write before this one may have failed and been read again.
      setConfig(input.viewId, input.change);
      const config = queryClient
        .getQueryData<SavedBoardView[]>(queryKey)
        ?.find((view) => view.id === input.viewId)?.viewConfig;
      if (!config) throw new UnknownViewVersionError(input.viewId);
      return boards.updateSavedViewConfig(
        boardId,
        input.viewId,
        config,
        versionOf(input.viewId),
      );
    },
    onMutate: async (input) => {
      await queryClient.cancelQueries({ queryKey });
      const previous = queryClient.getQueryData<SavedBoardView[]>(queryKey);
      setConfig(input.viewId, input.change);
      return { previous };
    },
    onSuccess: (written, input) => {
      // The next change before the refetch names the version this one made.
      queryClient.setQueryData<SavedBoardView[]>(queryKey, (views) =>
        views?.map((view) =>
          view.id === input.viewId
            ? { ...view, version: written.version }
            : view,
        ),
      );
    },
    onError: (_error, _input, context) => {
      queryClient.setQueryData(queryKey, context?.previous);
    },
    // The next write goes out only after this. A failed write is read again first, and by a plain read: a
    // refetch waits while the tab is hidden and does nothing once the board is closed. After a good one the
    // read waits for the last write, or it would draw the settings without the changes still on their way.
    onSettled: async (_written, error, { turn }) => {
      try {
        if (error) {
          await queryClient.cancelQueries({ queryKey, exact: true });
          queryClient.setQueryData(
            queryKey,
            await boards.listSavedViews(boardId),
          );
        } else if (queryClient.isMutating({ mutationKey: configKey }) <= 1)
          await refresh();
      } catch {
        // Not readable now: the refetch tries again and says so.
        void refresh();
      } finally {
        turn.end();
      }
    },
  });
  const saveConfig = useCallback(
    (input: ViewConfigInput) =>
      writeConfig({ ...input, turn: takeTurn(queryClient, configLine) }),
    [configLine, queryClient, writeConfig],
  );

  return {
    views: query.data ?? [],
    isLoading: query.isLoading,
    isError: query.isError,
    error: query.error,
    refetch: query.refetch,
    create: create.mutateAsync,
    rename: rename.mutateAsync,
    setVisibility: setVisibility.mutateAsync,
    setDefault: setDefault.mutateAsync,
    remove: remove.mutateAsync,
    archive: archive.mutateAsync,
    unarchive: unarchive.mutateAsync,
    archivedViews: archivedQuery.data ?? [],
    saveConfig,
    isSaving: configPending || create.isPending,
  };
}

/** What a caller of `updateViewConfig` hears once the write ended. */
export interface ViewConfigWriteResult {
  readonly onSuccess?: () => void;
  readonly onError?: (error: unknown) => void;
}

/**
 * The saved view a board screen reads and writes: its layout and config. The
 * view comes from the selection (the tabs) given here or by
 * `BoardViewSelectionProvider`. A board with no view of that layout shows the
 * defaults, and the first change saves a view of that layout.
 */
export function useBoardView(
  boardId: string,
  workspaceId?: string,
  selection?: BoardViewSelection,
) {
  const inherited = useContext(BoardViewSelectionContext);
  const wanted = selection ?? inherited;
  const saved = useSavedViews(boardId, workspaceId);
  const active = pickSavedView(saved.views, wanted);
  const viewMode: ViewMode = active?.viewMode ?? wanted.mode ?? "table";
  const viewConfig = active?.viewConfig ?? defaultTableViewConfig;
  const { create, saveConfig } = saved;

  const creating = useRef<Promise<SavedBoardView> | null>(null);

  const updateViewConfig = useCallback(
    (change: ViewConfigChange, result?: ViewConfigWriteResult) => {
      const write = async (): Promise<void> => {
        if (active) {
          await saveConfig({ viewId: active.id, change });
          return;
        }
        // The view this change belongs to is being made: save to it after, or make it when that failed.
        const made = await creating.current?.catch(() => null);
        if (made) {
          await saveConfig({ viewId: made.id, change });
          return;
        }
        if (creating.current) return write();
        const making = create({
          viewMode,
          viewConfig: applyViewConfigChange(viewConfig, change),
        }).finally(() => {
          creating.current = null;
        });
        creating.current = making;
        await making;
      };
      void write().then(
        () => result?.onSuccess?.(),
        (error: unknown) => result?.onError?.(error),
      );
    },
    [active, create, saveConfig, viewConfig, viewMode],
  );

  return useMemo(
    () => ({
      viewId: active?.id,
      viewMode,
      viewConfig,
      updateViewConfig,
      isLoading: saved.isLoading,
      error: saved.error,
      isSaving: saved.isSaving,
    }),
    [
      active?.id,
      saved.error,
      saved.isLoading,
      saved.isSaving,
      updateViewConfig,
      viewConfig,
      viewMode,
    ],
  );
}
