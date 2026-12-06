/**
 * Documents: a page's activity feed (UC-DCT-J08), as the producer's
 * `Documents.Pages.GetPageActivity` route. A readable page answers a fixed
 * sample feed (newest first) so the Activity tab can be reviewed with lines;
 * a page the viewer cannot open is 404.
 *
 * Operations:
 *   docs.pages.activity  GET /pages/:pageId/activity
 */
import { defineMockOperation } from "../../operations/types";
import { notFound, ok } from "../../transport/create-response";

const SAMPLE_ACTORS = ["Trần Thu Lan", "Lê Minh Quân"] as const;
const SAMPLE_FACTS = [
  {
    type: "docs.page-comment-resolved",
    action: "resolved a comment",
    at: "2026-10-12T08:40:00.000Z",
  },
  {
    type: "docs.page-commented",
    action: "commented on the page",
    at: "2026-10-12T05:40:00.000Z",
  },
  {
    type: "docs.page-restored",
    action: "restored the page",
    at: "2026-10-11T07:40:00.000Z",
  },
  {
    type: "docs.page-trashed",
    action: "moved the page to trash",
    at: "2026-10-11T04:40:00.000Z",
  },
  {
    type: "docs.page-moved",
    action: "moved the page",
    at: "2026-10-10T06:40:00.000Z",
  },
  {
    type: "docs.page-created",
    action: "created the page",
    at: "2026-10-07T10:40:00.000Z",
  },
] as const;

export const pageActivityOperations = [
  defineMockOperation<{ pageId: string }>({
    id: "docs.pages.activity",
    contract: {
      kind: "openapi",
      operationId: "Documents.Pages.GetPageActivity",
    },
    method: "GET",
    route: "/pages/:pageId/activity",
    async handle({ params, store }) {
      const page = store.getPage(params.pageId);
      if (!page || page.trashedAt) return notFound("Page not found");
      const data = SAMPLE_FACTS.map((fact, index) => ({
        id: `mock-page-activity-${index + 1}`,
        actorId: `mock-user-${(index % 2) + 1}`,
        actorName: SAMPLE_ACTORS[index % 2],
        action: fact.action,
        resourceKind: "documents.page",
        resourceId: params.pageId,
        resourceTitle: page.title,
        createdAt: fact.at,
        type: fact.type,
      }));
      return ok({ data, total: data.length, page: 1, pageSize: 20 });
    },
  }),
];
