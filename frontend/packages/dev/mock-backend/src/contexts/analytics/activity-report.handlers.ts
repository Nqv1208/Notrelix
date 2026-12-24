/**
 * Analytics — the read-only activity reports the producer serves (real contracts, not gaps):
 *
 *   Analytics.Reports.GetDocumentsActivityReport     — GET /workspaces/:workspaceId/documents-report
 *   Analytics.Reports.GetCollaborationActivityReport — GET /workspaces/:workspaceId/collaboration-report
 *   Analytics.Reports.GetIntegrationSyncReport       — GET /workspaces/:workspaceId/integration-report (owner and admin)
 *
 * The first two count, per week (weeks start on Monday, UTC), only what is on a Page or Board the member can read. The third
 * counts the finished deliveries of each connection; a calendar connection keeps no count, so its counts are null.
 */
import { isoOfMs } from "../../state/clock";
import type { MockStore } from "../../state/mock-store";
import { defineMockOperation } from "../../operations/types";
import {
  forbidden,
  notFound,
  ok,
  validationError,
  type MockHttpResult,
} from "../../transport/create-response";
import { canReadBoard } from "../work-management/boards.handlers";
import { weeksOf, weekStarts } from "./work-report.handlers";

const DAY_MS = 86_400_000;

type WorkspaceParams = { workspaceId: string };

/** The Pages the member can read: not in the trash, and in no Space they have no access to. */
function readablePages(store: MockStore, workspaceId: string) {
  const viewer = store.spaceViewer(workspaceId);
  return store
    .getPages(workspaceId)
    .filter(
      (page) =>
        !page.spaceId || store.spaces.accessFor(page.spaceId, viewer) !== null,
    );
}

function readableBoards(store: MockStore, workspaceId: string) {
  return store
    .getBoards(workspaceId)
    .filter((board) => !board.isArchived && canReadBoard(board.id, store));
}

/** The refusal a report answers with, or the number of weeks it covers. */
function weeksOrRefusal(
  store: MockStore,
  workspaceId: string,
  rawWeeks: string | undefined,
  adminOnly: boolean,
): number | MockHttpResult {
  if (!store.getWorkspace(workspaceId)) return notFound("Workspace not found");
  const role = store.getCurrentMemberRole(workspaceId);
  if (!role || (adminOnly && role !== "owner" && role !== "admin"))
    return forbidden();
  return weeksOf(rawWeeks) ?? validationError({ Weeks: ["Out of range."] });
}

/** One entry per week, counted from the instants that fall in it and are not in the future. */
function perWeek<T>(
  nowMs: number,
  weeks: number,
  count: (inWeek: (at: string) => boolean) => T,
): (T & { weekStart: string })[] {
  return weekStarts(nowMs, weeks).map((start) => ({
    weekStart: isoOfMs(start),
    ...count((at) => {
      const ms = Date.parse(at);
      return ms >= start && ms < start + 7 * DAY_MS && ms <= nowMs;
    }),
  }));
}

export const activityReportOperations = [
  defineMockOperation<WorkspaceParams, never, unknown>({
    id: "analytics.documentsReport",
    contract: {
      kind: "openapi",
      operationId: "Analytics.Reports.GetDocumentsActivityReport",
    },
    method: "GET",
    route: "/workspaces/:workspaceId/documents-report",
    async handle({ params, query, store }) {
      const weeks = weeksOrRefusal(
        store,
        params.workspaceId,
        query.weeks,
        false,
      );
      if (typeof weeks !== "number") return weeks;
      const now = store.getClock().now();
      const pages = readablePages(store, params.workspaceId).map((page) => ({
        createdAt: page.createdAt,
        edits: store.docsHistory.listVersions(page.id).map((v) => v.createdAt),
      }));
      return ok({
        generatedAt: now.toISOString(),
        pageCount: pages.length,
        perWeek: perWeek(now.getTime(), weeks, (inWeek) => ({
          created: pages.filter((page) => inWeek(page.createdAt)).length,
          edited: pages.filter((page) => page.edits.some(inWeek)).length,
        })),
      });
    },
  }),

  defineMockOperation<WorkspaceParams, never, unknown>({
    id: "analytics.collaborationReport",
    contract: {
      kind: "openapi",
      operationId: "Analytics.Reports.GetCollaborationActivityReport",
    },
    method: "GET",
    route: "/workspaces/:workspaceId/collaboration-report",
    async handle({ params, query, store }) {
      const weeks = weeksOrRefusal(
        store,
        params.workspaceId,
        query.weeks,
        false,
      );
      if (typeof weeks !== "number") return weeks;
      const now = store.getClock().now();
      const pages = readablePages(store, params.workspaceId);
      const boards = readableBoards(store, params.workspaceId);
      const comments = [
        ...pages.flatMap((page) => store.getPageComments(page.id)),
        ...boards
          .flatMap((board) => store.getLists(board.id))
          .flatMap((list) => store.getCards(list.id))
          .filter((card) => !card.isArchived)
          .flatMap((card) => store.getCardComments(card.id)),
      ];
      return ok({
        generatedAt: now.toISOString(),
        boardCount: boards.length,
        pageCount: pages.length,
        perWeek: perWeek(now.getTime(), weeks, (inWeek) => {
          const written = comments.filter((c) => inWeek(c.createdAt));
          return {
            comments: written.length,
            mentions: written.reduce(
              (sum, c) => sum + (c.mentionedUserIds?.length ?? 0),
              0,
            ),
          };
        }),
      });
    },
  }),

  defineMockOperation<WorkspaceParams, never, unknown>({
    id: "analytics.integrationReport",
    contract: {
      kind: "openapi",
      operationId: "Analytics.Reports.GetIntegrationSyncReport",
    },
    method: "GET",
    route: "/workspaces/:workspaceId/integration-report",
    async handle({ params, query, store }) {
      const weeks = weeksOrRefusal(
        store,
        params.workspaceId,
        query.weeks,
        true,
      );
      if (typeof weeks !== "number") return weeks;
      const now = store.getClock().now();
      const since = weekStarts(now.getTime(), weeks)[0] ?? now.getTime();
      const connectionId = query.connectionId ?? null;
      const connections = store.integrations
        .list()
        .filter((c) => connectionId === null || c.id === connectionId)
        .map((connection) => {
          const counted = connection.provider !== "google-calendar";
          const finished = store.integrations
            .deliveriesOf(connection.id)
            .filter(
              (d) =>
                Date.parse(d.createdAt) >= since &&
                (d.status === "Sent" || d.status === "Failed"),
            );
          const lastSuccessAt =
            [
              connection.lastSuccessAt,
              ...store.integrations
                .calendarBindings()
                .filter((b) => b.connectionId === connection.id)
                .map((b) => b.lastSyncedAt),
            ]
              .filter((at): at is string => at !== null)
              .sort()
              .at(-1) ?? null;
          return {
            connectionId: connection.id,
            provider: connection.provider,
            syncHealth: connection.status === "error" ? "failed" : "idle",
            syncs: counted ? finished.length : null,
            failures: counted
              ? finished.filter((d) => d.status === "Failed").length
              : null,
            lastSuccessAt,
            daysSinceLastSuccess:
              lastSuccessAt === null
                ? null
                : Math.max(
                    0,
                    Math.floor(
                      (now.getTime() - Date.parse(lastSuccessAt)) / DAY_MS,
                    ),
                  ),
          };
        });
      return ok({
        generatedAt: now.toISOString(),
        since: isoOfMs(since),
        weeks,
        connections,
      });
    },
  }),
];
