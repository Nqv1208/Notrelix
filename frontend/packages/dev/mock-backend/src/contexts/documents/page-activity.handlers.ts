/**
 * Documents: a page's activity feed (UC-DCT-J08), as the producer's
 * `Documents.Pages.GetPageActivity` route. The mock records no facts, so a
 * readable page has an empty feed; a page the viewer cannot open is 404.
 *
 * Operations:
 *   docs.pages.activity  GET /pages/:pageId/activity
 */
import { defineMockOperation } from "../../operations/types";
import { notFound, ok } from "../../transport/create-response";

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
      return ok({ data: [], total: 0, page: 1, pageSize: 20 });
    },
  }),
];
