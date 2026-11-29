/**
 * Work Management: where the viewer stopped reading an item's comments
 * (UC-COL-G14), as the producer's `Collaboration.ReadStates` item routes. The
 * boundary only moves forward; the unread count is derived: comments by
 * someone else created after it.
 *
 * Operations:
 *   cards.readState      GET /board-items/:cardId/read-state
 *   cards.markRead       PUT /board-items/:cardId/read-state
 */
import { defineMockOperation } from "../../operations/types";
import { noContent, notFound, ok } from "../../transport/create-response";
import type { MockStore } from "../../state/mock-store";

interface Boundary {
  readonly commentId: string;
  readonly at: string;
}

/** Each viewer's boundary on each item, per store. */
const boundariesByStore = new WeakMap<MockStore, Map<string, Boundary>>();

function boundaries(store: MockStore): Map<string, Boundary> {
  let map = boundariesByStore.get(store);
  if (!map) {
    map = new Map();
    boundariesByStore.set(store, map);
  }
  return map;
}

const keyOf = (store: MockStore, cardId: string) =>
  `${store.getCurrentUser().id}:${cardId}`;

/** Comments by someone else after the viewer's boundary: the card's unread dot. */
export function unreadCommentCount(store: MockStore, cardId: string): number {
  const me = store.getCurrentUser().id;
  const boundary = boundaries(store).get(keyOf(store, cardId));
  return store
    .getCardComments(cardId)
    .filter(
      (c) =>
        c.userId !== me &&
        (!boundary || Date.parse(c.createdAt) > Date.parse(boundary.at)),
    ).length;
}

export const itemReadStateOperations = [
  defineMockOperation<{ cardId: string }>({
    id: "cards.readState",
    contract: {
      kind: "openapi",
      operationId: "Collaboration.ReadStates.GetBoardItemReadState",
    },
    method: "GET",
    route: "/board-items/:cardId/read-state",
    async handle({ params, store }) {
      if (!store.getCard(params.cardId)) return notFound("Card not found");
      const boundary = boundaries(store).get(keyOf(store, params.cardId));
      const unreadCount = unreadCommentCount(store, params.cardId);
      return ok({
        lastReadCommentId: boundary?.commentId ?? null,
        lastReadAt: boundary?.at ?? null,
        unreadCount,
      });
    },
  }),
  defineMockOperation<{ cardId: string }>({
    id: "cards.markRead",
    contract: {
      kind: "openapi",
      operationId: "Collaboration.ReadStates.MarkBoardItemCommentsRead",
    },
    method: "PUT",
    route: "/board-items/:cardId/read-state",
    async handle({ params, store, body }) {
      if (!store.getCard(params.cardId)) return notFound("Card not found");
      const upTo = (body as { upToCommentId?: string } | null)?.upToCommentId;
      const comment = store
        .getCardComments(params.cardId)
        .find((c) => c.id === upTo);
      if (!comment) return notFound("Comment not found");
      const key = keyOf(store, params.cardId);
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
