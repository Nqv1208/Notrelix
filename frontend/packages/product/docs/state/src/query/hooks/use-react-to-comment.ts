import { useMutation, useQueryClient } from "@tanstack/react-query";
import type { PageComment } from "@notrelix/docs-core";
import { createCommentApi } from "../../api/comment.api";
import type { DocsApiClient, PageApiEndpoints } from "../../api/page.api";
import { docsQueryKeys } from "../keys";

export interface ReactToCommentInput {
  commentId: string;
  emoji: string;
  /** Adds the viewer's emoji; false withdraws it. */
  on: boolean;
  /** Who the viewer is, for the chip's tooltip until the list is read again. */
  viewer: { userId: string; name: string };
}

/** Moves one emoji of the viewer on a comment's chips at once, then reads the comments again. */
export function applyReaction(
  comments: readonly PageComment[],
  input: ReactToCommentInput,
): PageComment[] {
  return comments.map((comment) => {
    if (comment.id !== input.commentId) return comment;
    const reactions = [...(comment.reactions ?? [])];
    const at = reactions.findIndex((r) => r.emoji === input.emoji);
    const current = at >= 0 ? reactions[at] : undefined;
    if (current?.reactedByMe === input.on) return comment;
    if (input.on) {
      const next = current
        ? {
            ...current,
            count: current.count + 1,
            reactedByMe: true,
            users: [...current.users, input.viewer],
          }
        : {
            emoji: input.emoji,
            count: 1,
            reactedByMe: true,
            users: [input.viewer],
          };
      if (at >= 0) reactions[at] = next;
      else reactions.push(next);
    } else if (current) {
      const count = current.count - 1;
      if (count <= 0) reactions.splice(at, 1);
      else
        reactions[at] = {
          ...current,
          count,
          reactedByMe: false,
          users: current.users.filter((u) => u.userId !== input.viewer.userId),
        };
    }
    return { ...comment, reactions };
  });
}

/** `Collaboration.Comments.AddPageCommentReaction` / `RemovePageCommentReaction` (UC-COL-A11). */
export function createUseReactToComment(
  api: DocsApiClient,
  endpoints: PageApiEndpoints,
) {
  const commentApi = createCommentApi(api, endpoints);
  return function useReactToComment(workspaceId: string, pageId: string) {
    const queryClient = useQueryClient();
    const key = docsQueryKeys.comments(workspaceId, pageId);
    return useMutation({
      mutationFn: (input: ReactToCommentInput) =>
        commentApi.setReaction(pageId, input.commentId, input.emoji, input.on),
      onMutate: async (input) => {
        await queryClient.cancelQueries({ queryKey: key });
        const previous = queryClient.getQueryData<PageComment[]>(key);
        if (previous)
          queryClient.setQueryData(key, applyReaction(previous, input));
        return { previous };
      },
      onError: (_error, _input, context) => {
        if (context?.previous) queryClient.setQueryData(key, context.previous);
      },
      onSettled: () => {
        queryClient.invalidateQueries({ queryKey: key });
      },
    });
  };
}
