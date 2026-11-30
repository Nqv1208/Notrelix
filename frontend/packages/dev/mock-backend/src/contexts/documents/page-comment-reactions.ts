/**
 * Reactions on page comments (UC-COL-A11), as the producer answers them: one
 * per person, emoji and comment, from the six-emoji palette. Held per store.
 */
import type { MockStore } from "../../state/mock-store";

export const PAGE_REACTION_PALETTE = ["👍", "❤️", "😄", "🎉", "👀", "🚀"];

const byStore = new WeakMap<MockStore, Map<string, Map<string, Set<string>>>>();

function emojisOf(store: MockStore, commentId: string) {
  let comments = byStore.get(store);
  if (!comments) {
    comments = new Map();
    byStore.set(store, comments);
  }
  let emojis = comments.get(commentId);
  if (!emojis) {
    emojis = new Map();
    comments.set(commentId, emojis);
  }
  return emojis;
}

/** Adds (`on`) or withdraws the person's emoji; a repeat changes nothing. */
export function setPageCommentReaction(
  store: MockStore,
  commentId: string,
  userId: string,
  emoji: string,
  on: boolean,
): void {
  const emojis = emojisOf(store, commentId);
  const people = emojis.get(emoji) ?? new Set<string>();
  if (on) people.add(userId);
  else people.delete(userId);
  if (people.size > 0) emojis.set(emoji, people);
  else emojis.delete(emoji);
}

/** The comment's reactions in palette order, as `ReactionSummaryDto`. */
export function pageCommentReactions(store: MockStore, commentId: string) {
  const me = store.getCurrentUser().id;
  const emojis = emojisOf(store, commentId);
  return PAGE_REACTION_PALETTE.filter((emoji) => emojis.has(emoji)).map(
    (emoji) => {
      const people = [...(emojis.get(emoji) ?? [])];
      return {
        emoji,
        count: people.length,
        reactedByMe: people.includes(me),
        users: people.map((userId) => ({
          userId,
          name: store.getUser(userId)?.name ?? "",
        })),
      };
    },
  );
}
