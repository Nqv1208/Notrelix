/**
 * Documents: who follows a page (UC-COL-B17), as the producer's
 * `Collaboration.Watchers` page routes. A follow is a set entry: a second
 * follow or unfollow changes nothing. A page the viewer cannot open is 404.
 *
 * Operations:
 *   docs.pages.followingState  GET    /pages/:pageId/following
 *   docs.pages.follow          PUT    /pages/:pageId/following
 *   docs.pages.unfollow        DELETE /pages/:pageId/following
 */
import { defineMockOperation } from "../../operations/types";
import { noContent, notFound, ok } from "../../transport/create-response";
import type { MockStore } from "../../state/mock-store";

/** Followers of each page, per store (a fresh store starts with none). */
const followersByStore = new WeakMap<MockStore, Map<string, Set<string>>>();

function followersOf(store: MockStore, pageId: string): Set<string> {
  let pages = followersByStore.get(store);
  if (!pages) {
    pages = new Map();
    followersByStore.set(store, pages);
  }
  let followers = pages.get(pageId);
  if (!followers) {
    followers = new Set();
    pages.set(pageId, followers);
  }
  return followers;
}

function readable(store: MockStore, pageId: string): boolean {
  const page = store.getPage(pageId);
  return Boolean(page && !page.trashedAt);
}

export const pageFollowingOperations = [
  defineMockOperation<{ pageId: string }>({
    id: "docs.pages.followingState",
    contract: {
      kind: "openapi",
      operationId: "Collaboration.Watchers.GetPageFollowing",
    },
    method: "GET",
    route: "/pages/:pageId/following",
    async handle({ params, store }) {
      if (!readable(store, params.pageId)) return notFound("Page not found");
      const me = store.getCurrentUser().id;
      const followers = [...followersOf(store, params.pageId)];
      return ok({
        following: followers.includes(me),
        followers: followers.map((userId) => ({
          userId,
          name: store.getUser(userId)?.name ?? "",
        })),
      });
    },
  }),
  defineMockOperation<{ pageId: string }>({
    id: "docs.pages.follow",
    contract: {
      kind: "openapi",
      operationId: "Collaboration.Watchers.FollowPage",
    },
    method: "PUT",
    route: "/pages/:pageId/following",
    async handle({ params, store }) {
      if (!readable(store, params.pageId)) return notFound("Page not found");
      followersOf(store, params.pageId).add(store.getCurrentUser().id);
      return noContent();
    },
  }),
  defineMockOperation<{ pageId: string }>({
    id: "docs.pages.unfollow",
    contract: {
      kind: "openapi",
      operationId: "Collaboration.Watchers.UnfollowPage",
    },
    method: "DELETE",
    route: "/pages/:pageId/following",
    async handle({ params, store }) {
      if (!readable(store, params.pageId)) return notFound("Page not found");
      followersOf(store, params.pageId).delete(store.getCurrentUser().id);
      return noContent();
    },
  }),
];
