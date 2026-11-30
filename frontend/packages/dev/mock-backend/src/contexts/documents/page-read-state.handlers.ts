/**
 * Documents: where the viewer stopped reading a page's comments (UC-COL-G14),
 * as the producer's `Collaboration.ReadStates` page routes. The boundary only
 * moves forward; the unread count is derived: comments by someone else created
 * after it.
 *
 * Operations:
 *   docs.pages.readState      GET /pages/:pageId/read-state
 *   docs.pages.markRead       PUT /pages/:pageId/read-state
 */
import { defineMockOperation } from "../../operations/types";
import { noContent, notFound, ok } from "../../transport/create-response";
import type { MockStore } from "../../state/mock-store";

interface Boundary {
  readonly commentId: string;
  readonly at: string;
}

/** Each viewer's boundary on each page, per store. */
const boundariesByStore = new WeakMap<MockStore, Map<string, Boundary>>();

function boundaries(store: MockStore): Map<string, Boundary> {
  let map = boundariesByStore.get(store);
  if (!map) {
    map = new Map();
    boundariesByStore.set(store, map);
  }
  return map;
}

const keyOf = (store: MockStore, pageId: string) =>
  `${store.getCurrentUser().id}:${pageId}`;

export const pageReadStateOperations = [
  defineMockOperation<{ pageId: string }>({
    id: "docs.pages.readState",
    contract: {
      kind: "openapi",
      operationId: "Collaboration.ReadStates.GetPageReadState",
    },
    method: "GET",
    route: "/pages/:pageId/read-state",
    async handle({ params, store }) {
      if (!store.getPage(params.pageId)) return notFound("Page not found");
      const me = store.getCurrentUser().id;
      const boundary = boundaries(store).get(keyOf(store, params.pageId));
      const unreadCount = store
        .getPageComments(params.pageId)
        .filter(
          (c) =>
            c.userId !== me &&
            (!boundary || Date.parse(c.createdAt) > Date.parse(boundary.at)),
        ).length;
      return ok({
        lastReadCommentId: boundary?.commentId ?? null,
        lastReadAt: boundary?.at ?? null,
        unreadCount,
      });
    },
  }),
  defineMockOperation<{ pageId: string }>({
    id: "docs.pages.markRead",
    contract: {
      kind: "openapi",
      operationId: "Collaboration.ReadStates.MarkPageCommentsRead",
    },
    method: "PUT",
    route: "/pages/:pageId/read-state",
    async handle({ params, store, body }) {
      if (!store.getPage(params.pageId)) return notFound("Page not found");
      const upTo = (body as { upToCommentId?: string } | null)?.upToCommentId;
      const comment = store
        .getPageComments(params.pageId)
        .find((c) => c.id === upTo);
      if (!comment) return notFound("Comment not found");
      const key = keyOf(store, params.pageId);
      const current = boundaries(store).get(key);
      if (!current || Date.parse(comment.createdAt) > Date.parse(current.at)) {
        boundaries(store).set(key, {
          commentId: comment.id,
          at: comment.createdAt,
        });
      }
      return noContent();
    },
  }),
];
