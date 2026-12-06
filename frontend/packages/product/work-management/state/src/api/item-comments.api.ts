import type { NotrelixClient } from "@notrelix/contracts";
import { endpoints } from "@notrelix/contracts";
import type { OperationRequestBody } from "@notrelix/contracts";
import type { CreateCardUpdateInput } from "@notrelix/work-management-core";
import { mapCommentDtoToCardUpdate } from "./board-api-mappers";

type CreateCommentOp = "Collaboration.Comments.CreateBoardItemComment";
type CreateCommentBody = OperationRequestBody<CreateCommentOp>;

type UpdateCommentOp = "Collaboration.Comments.Update";
type UpdateCommentBody = OperationRequestBody<UpdateCommentOp>;

export function createCommentApi(client: NotrelixClient) {
  const api = client.api;
  return {
    async getCardUpdates(cardId: string) {
      const comments = await api.get<any>(
        endpoints.boardItems.comments(cardId),
      );
      return (comments || []).map((comment: any) =>
        mapCommentDtoToCardUpdate(comment, cardId),
      );
    },

    /** One page of the comments, oldest first; `nextCursor` goes back as `cursor` for the next one. */
    async getCardUpdatesPage(cardId: string, cursor?: string) {
      const page = await api.get<{
        items?: unknown[] | null;
        nextCursor?: string | null;
      }>(
        `${endpoints.boardItems.commentsPage(cardId)}${
          cursor ? `?cursor=${encodeURIComponent(cursor)}` : ""
        }`,
      );
      return {
        items: (page?.items ?? []).map((comment: any) =>
          mapCommentDtoToCardUpdate(comment, cardId),
        ),
        nextCursor: page?.nextCursor ?? null,
      };
    },

    async createCardUpdate(input: CreateCardUpdateInput) {
      const body: CreateCommentBody = {
        contentMd: input.body,
        // The people the comment names are notified (mention chain).
        mentionedUserIds: input.mentionUserIds?.length
          ? [...input.mentionUserIds]
          : undefined,
        mentionedTeamIds: input.mentionTeamIds?.length
          ? [...input.mentionTeamIds]
          : undefined,
        parentCommentId: input.parentCommentId,
      };
      const id = await api.post<any>(
        endpoints.boardItems.comments(input.cardId),
        body,
        input.idempotencyKey ? { idempotencyKey: input.idempotencyKey } : {},
      );
      return {
        id,
        cardId: input.cardId,
        author: {
          id: "current-user",
          userId: "current-user",
          name: "You",
          initials: "Y",
          color: "var(--primary)",
        },
        body: input.body,
        mentionUserIds: input.mentionUserIds,
        attachmentIds: input.attachmentIds,
        createdAt: new Date().toISOString(),
      };
    },

    /** `Collaboration.Comments.Update`: the version the list returned goes with the text; a stale one is refused (412). */
    async updateCardUpdate(
      updateId: string,
      bodyText: string,
      expectedVersion: number,
    ): Promise<void> {
      const body: UpdateCommentBody = {
        contentMd: bodyText,
        expectedVersion,
      };
      await api.patch<void>(`/comments/${updateId}`, body);
    },

    async setCommentReaction(
      cardId: string,
      commentId: string,
      emoji: string,
      on: boolean,
    ): Promise<void> {
      const path = `${endpoints.boardItems.comments(cardId)}/${commentId}/reactions/${encodeURIComponent(emoji)}`;
      if (on) await api.put<void>(path);
      else await api.delete<void>(path);
    },

    /** `Collaboration.Comments.Delete`: the version the list returned goes in the query; a stale one is refused (412). */
    async deleteCardUpdate(
      updateId: string,
      expectedVersion: number,
    ): Promise<void> {
      await api.delete<void>(
        `/comments/${updateId}?expectedVersion=${expectedVersion}`,
      );
    },

    /** `Collaboration.Comments.Restore`: the author's undo of their own delete, or a moderator bringing a comment back. */
    async restoreCardUpdate(updateId: string): Promise<void> {
      await api.post<void>(`/comments/${updateId}/restore`, {});
    },

    /**
     * `Collaboration.Comments.Resolve` (`resolved`) or `Reopen`: the thread starter or an editor of the item.
     * Resolving a resolved thread, or reopening an active one, is a no-op on the server.
     */
    async setCardUpdateResolved(
      updateId: string,
      resolved: boolean,
      expectedVersion: number,
    ): Promise<void> {
      // The version the list returned; a thread changed since is refused (412, UC-COL-H02).
      const path = resolved
        ? endpoints.comments.resolve(updateId)
        : endpoints.comments.reopen(updateId);
      await api.post<void>(`${path}?expectedVersion=${expectedVersion}`, {});
    },
  };
}
