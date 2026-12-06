import type { PageComment } from "@notrelix/docs-core";
import type { CommentDtoApi } from "../dto";

export function mapComment(dto: CommentDtoApi, pageId: string): PageComment {
  return {
    id: dto.id,
    pageId,
    blockId: null,
    authorId: dto.userId,
    body: dto.contentMd,
    mentionIds: [],
    anchor: dto.anchor ?? null,
    resolved: !!dto.resolvedAt,
    createdAt: dto.createdAt,
    updatedAt: dto.createdAt,
    version: dto.version,
    parentId: dto.parentCommentId ?? null,
    ...(dto.canDelete ? { canDelete: true } : {}),
    reactions: (dto.reactions ?? [])
      .filter(
        (reaction) => Boolean(reaction.emoji) && (reaction.count ?? 0) > 0,
      )
      .map((reaction) => ({
        emoji: reaction.emoji ?? "",
        count: reaction.count ?? 0,
        reactedByMe: reaction.reactedByMe === true,
        users: (reaction.users ?? [])
          .filter((user) => Boolean(user.userId))
          .map((user) => ({
            userId: user.userId ?? "",
            name: user.name ?? "",
          })),
      })),
  };
}
