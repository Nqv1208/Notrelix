import type { ReactNode } from "react";
import {
  WorkManagementTestScope,
  createBoardPreferenceApi,
  defaultTableViewConfig,
  type WorkManagementServices,
} from "@notrelix/work-management-state";
import {
  parseSavedFilterCriteria,
  parseTableColumnPreference,
  serializeSavedFilterCriteria,
  serializeTableColumnPreference,
  type SavedBoardView,
  type SavedFilterCriteria,
  type TableColumnPreference,
  type ViewConfig,
  type ViewMode,
} from "@notrelix/work-management-core";
import {
  erpBoardScenario,
  erpOwnerAccess,
} from "@notrelix/work-management-testing";

/** One write that reached the server, taken or refused; in the order they arrived. */
export interface SavedWrite {
  readonly to: string;
  readonly value: unknown;
}

/**
 * A server that holds one member's view settings: it answers a read with what
 * it holds, takes a write only when the test lets it, and refuses a shared
 * write that names an old version, as the real one does. The member's own
 * settings reach it through the real API client, which queues their writes.
 */
export function savedViewServer(start: {
  columns?: TableColumnPreference;
  criteria?: SavedFilterCriteria;
  config?: Partial<ViewConfig>;
  mode?: ViewMode;
  /** The saved views of the board; a board with none has nowhere to keep the settings. */
  viewIds?: readonly string[];
}) {
  const scenario = erpBoardScenario();
  const preferences: Record<
    string,
    { columns: TableColumnPreference; criteria: SavedFilterCriteria }
  > = {};
  const preferenceOf = (viewId: string) =>
    (preferences[viewId] ??= {
      columns: start.columns ?? {},
      criteria: start.criteria ?? {},
    });
  let views: SavedBoardView[] = (start.viewIds ?? ["view-1"]).map((id) => ({
    id,
    name: id,
    viewMode: start.mode ?? "table",
    viewConfig: { ...defaultTableViewConfig, ...start.config },
    isDefault: true,
    visibility: "board",
    createdBy: null,
    version: 1,
  })) as unknown as SavedBoardView[];
  const writes: SavedWrite[] = [];
  const failures: unknown[] = [];
  const slow: Promise<unknown>[] = [];
  let readAnswer: Promise<unknown> = Promise.resolve();
  let writeAnswer: Promise<unknown> = Promise.resolve();
  let readFailure: unknown;

  /** Records the write, waits for the test, then stores it or refuses it. */
  const take = async <T,>(to: string, value: unknown, store: () => T) => {
    writes.push({ to, value });
    const failure = failures.shift();
    await slow.shift();
    await writeAnswer;
    if (failure) throw failure;
    return store();
  };
  const viewOf = (viewId: string) => views.find((view) => view.id === viewId)!;

  const viewIn = (url: string) => url.split("/").at(-1)!;
  const preferenceTransport = {
    api: {
      get: async (url: string) => {
        const held = preferenceOf(viewIn(url));
        const failure = readFailure;
        await readAnswer;
        if (failure) throw failure;
        return {
          criteria: serializeSavedFilterCriteria(held.criteria),
          columns: serializeTableColumnPreference(held.columns),
        };
      },
      put: (url: string, body: { criteria?: string; columns?: string }) => {
        const viewId = viewIn(url);
        const change =
          body.columns === undefined
            ? { criteria: parseSavedFilterCriteria(body.criteria) }
            : { columns: parseTableColumnPreference(body.columns) };
        return take(viewId, change.columns ?? change.criteria, () => {
          preferences[viewId] = { ...preferenceOf(viewId), ...change };
        });
      },
    },
  } as unknown as Parameters<typeof createBoardPreferenceApi>[0];

  const services = {
    boards: {
      getFullBoard: async () => scenario,
      listSavedViews: async () => views,
      createSavedView: (_board: string, input: Partial<SavedBoardView>) =>
        take("create", input.viewConfig, () => {
          const made = {
            ...input,
            id: `made-${views.length + 1}`,
            isDefault: false,
            createdBy: null,
            version: 1,
          } as unknown as SavedBoardView;
          views = [...views, made];
          return made;
        }),
      updateSavedViewConfig: (
        _board: string,
        viewId: string,
        viewConfig: ViewConfig,
        version: number,
      ) =>
        take(viewId, viewConfig, () => {
          if (viewOf(viewId).version !== version) throw oldVersion();
          views = views.map((view) =>
            view.id === viewId
              ? { ...view, viewConfig, version: version + 1 }
              : view,
          );
          return { version: version + 1 };
        }),
    },
    access: { getBoardAccess: async () => erpOwnerAccess() },
    boardPreferences: createBoardPreferenceApi(preferenceTransport),
  } as unknown as WorkManagementServices;

  const hold = (set: (until: Promise<unknown>) => void) => {
    let release: () => void = () => undefined;
    set(new Promise<void>((resolve) => (release = resolve)));
    return () => release();
  };

  return {
    boardId: scenario.board.id,
    workspaceId: scenario.board.workspaceId,
    writes,
    /** The next write is refused with this error. */
    refuseNext: (error: unknown = new Error("offline")) =>
      void failures.push(error),
    /** Keeps the answers back until the returned function runs. */
    holdReads: () => hold((until) => (readAnswer = until)),
    holdWrites: () => hold((until) => (writeAnswer = until)),
    /** Only the next write is stored late; one that arrives after it would be stored before it. */
    slowNextWrite: () => hold((until) => void slow.push(until)),
    failReads: (error: unknown) => void (readFailure = error),
    /** Someone else saves the shared view. */
    changeElsewhere: (viewId: string, change: Partial<ViewConfig>) => {
      views = views.map((view) =>
        view.id === viewId
          ? {
              ...view,
              viewConfig: { ...view.viewConfig, ...change },
              version: (view.version ?? 0) + 1,
            }
          : view,
      );
    },
    columns: (viewId = "view-1") => preferenceOf(viewId).columns,
    criteria: (viewId = "view-1") => preferenceOf(viewId).criteria,
    views: () => views,
    config: (viewId = "view-1") => viewOf(viewId).viewConfig,
    Scope: ({ children }: { readonly children: ReactNode }) => (
      <WorkManagementTestScope services={services}>
        {children}
      </WorkManagementTestScope>
    ),
  };
}

/** The refusal of a write that names an old version. */
export const oldVersion = () =>
  Object.assign(new Error("The view was changed by someone else."), {
    status: 412,
  });
