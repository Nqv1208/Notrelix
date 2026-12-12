/**
 * Analytics — the released Metric catalog the producer serves:
 *
 *   Analytics.Metrics.ListMetrics — GET /workspaces/:workspaceId/metrics
 *
 * One Metric per dashboard widget kind, all over Work Management facts. A member who may read no board is
 * offered none: a Metric whose source the caller cannot read is absent, not shown empty.
 */
import { defineMockOperation } from "../../operations/types";
import { forbidden, notFound, ok } from "../../transport/create-response";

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
        ? RELEASED_METRICS.filter(
            (m) =>
              search === "" ||
              m.name.toLowerCase().includes(search) ||
              m.meaning.toLowerCase().includes(search),
          )
        : [];
      return ok({ metrics });
    },
  }),
];
