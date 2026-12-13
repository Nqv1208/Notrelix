/**
 * Analytics — the released Metric catalog the producer serves:
 *
 *   Analytics.Metrics.ListMetrics — GET /workspaces/:workspaceId/metrics
 *   Analytics.Metrics.GetWorkItemCount — GET /workspaces/:workspaceId/metrics/work-item-count
 *
 * One Metric per dashboard widget kind, plus work-item-count (read from the placement projection, no widget kind),
 * all over Work Management facts. A member who may read no board is
 * offered none: a Metric whose source the caller cannot read is absent, not shown empty.
 */
import { defineMockOperation } from "../../operations/types";
import {
  forbidden,
  notFound,
  ok,
  validationError,
} from "../../transport/create-response";

const common = {
  version: 1,
  unit: "count",
  source: "WorkManagement",
  timeZone: "UTC",
  freshness: "Live",
  zeroRule:
    "0 is shown only when the boards are readable and hold no matching item; an unreadable or unavailable source is never 0",
} as const;

export const RELEASED_METRICS = [
  {
    ...common,
    id: "completed-vs-created",
    name: "Completed vs created",
    meaning:
      "Items created and Items completed in each week of the chosen period.",
    aggregation: "count of Items per week, by creation and by completion",
    filters: ["board", "space", "weeks"],
    timeBasis: "created and completed time",
  },
  {
    ...common,
    id: "items-by-status",
    name: "Items by status",
    meaning:
      "How many live Items sit in each status category (Todo, In progress, Review, Done, none).",
    aggregation: "count of live Items grouped by status category",
    filters: ["board", "space"],
    timeBasis: "none",
  },
  {
    ...common,
    id: "open-items-per-assignee",
    name: "Open items per person",
    meaning:
      "How many open Items each person holds, and how many of those are overdue.",
    aggregation: "count of open Items grouped by assignee",
    filters: ["board", "space", "person"],
    timeBasis: "none",
  },
  {
    ...common,
    id: "overdue-items",
    name: "Overdue items",
    meaning: "Open Items past their due time, the longest overdue first.",
    aggregation: "count and list of open Items past the due time",
    filters: ["board", "space"],
    timeBasis: "due time",
  },
];

export const WORK_ITEM_COUNT_METRIC = {
  ...common,
  id: "work-item-count",
  name: "Work item count",
  meaning:
    "How many Items sit on each Board and Group, active and archived, from the placement projection.",
  aggregation: "count of Items grouped by Board and Group, active or archived",
  filters: ["archive", "board", "group"],
  timeBasis: "none",
  freshness: "Projected",
  zeroRule:
    "0 is shown only when the projection has been built for the workspace; an unbuilt, unreadable or unavailable projection is unavailable, never 0",
} as const;

export const metricsOperations = [
  defineMockOperation<{ workspaceId: string }, never, unknown>({
    id: "analytics.listMetrics",
    contract: { kind: "openapi", operationId: "Analytics.Metrics.ListMetrics" },
    method: "GET",
    route: "/workspaces/:workspaceId/metrics",
    async handle({ params, query, store }) {
      if (!store.getWorkspace(params.workspaceId))
        return notFound("Workspace not found");
      if (!store.getCurrentMemberRole(params.workspaceId)) return forbidden();
      const readable = store
        .getBoards(params.workspaceId)
        .some((board) => !board.isArchived);
      const search = (query.search ?? "").trim().toLowerCase();
      const metrics = readable
        ? [...RELEASED_METRICS, WORK_ITEM_COUNT_METRIC].filter(
            (m) =>
              search === "" ||
              m.name.toLowerCase().includes(search) ||
              m.meaning.toLowerCase().includes(search),
          )
        : [];
      return ok({ metrics });
    },
  }),
  defineMockOperation<{ workspaceId: string }, never, unknown>({
    id: "analytics.getWorkItemCount",
    contract: {
      kind: "openapi",
      operationId: "Analytics.Metrics.GetWorkItemCount",
    },
    method: "GET",
    route: "/workspaces/:workspaceId/metrics/work-item-count",
    async handle({ params, query, store }) {
      if (!store.getWorkspace(params.workspaceId))
        return notFound("Workspace not found");
      if (!store.getCurrentMemberRole(params.workspaceId)) return forbidden();
      const archive = query.archive ?? "all";
      const groupBy = query.groupBy ?? "none";
      if (
        !["active", "archived", "all"].includes(archive) ||
        !["none", "board", "group"].includes(groupBy) ||
        "from" in query ||
        "to" in query
      )
        return validationError({
          query: ["Invalid work-item-count query"],
        });
      const cells: {
        boardId: string;
        groupId: string;
        archived: boolean;
      }[] = [];
      for (const board of store.getBoards(params.workspaceId))
        for (const list of store.getLists(board.id))
          for (const card of store.getCards(list.id))
            cells.push({
              boardId: board.id,
              groupId: list.id,
              archived: !!card.isArchived,
            });
      const generatedAt = store.getClock().isoNow();
      const base = {
        metricId: "work-item-count",
        metricVersion: 1,
        freshness: "Projected",
        generatedAt,
        archive,
        groupBy,
      };
      // An empty projection is unavailable, never 0.
      if (cells.length === 0)
        return ok({ ...base, state: "Unavailable", rows: [] });
      const count = (rows: typeof cells, wantArchived: boolean) =>
        rows.filter((c) => c.archived === wantArchived).length;
      const figures = (rows: typeof cells) => ({
        active: archive === "archived" ? null : count(rows, false),
        archived: archive === "active" ? null : count(rows, true),
      });
      const keys = new Map<string, typeof cells>();
      if (groupBy !== "none")
        for (const cell of cells) {
          const key =
            groupBy === "group"
              ? `${cell.boardId}/${cell.groupId}`
              : cell.boardId;
          keys.set(key, [...(keys.get(key) ?? []), cell]);
        }
      return ok({
        ...base,
        state: "Available",
        projectedThrough: generatedAt,
        ...figures(cells),
        rows: [...keys.values()].map((group) => ({
          boardId: group[0]?.boardId,
          groupId: groupBy === "group" ? group[0]?.groupId : null,
          ...figures(group),
        })),
      });
    },
  }),
];
