import { defineMockOperation } from "../../operations/types";
import {
  ok,
  created,
  notFound,
  type MockHttpResult,
} from "../../transport/create-response";
import {
  PAGE_REACTION_PALETTE,
  pageCommentReactions,
  setPageCommentReaction,
} from "./page-comment-reactions";
type CommentDtoApi = any;

export const commentsOperations = [
  // ─── GET /pages/:pageId/comments ────────────────────────────────────────

  defineMockOperation<{ pageId: string }, never, CommentDtoApi[]>({
    id: "docs.comments.list",
    contract: {
      kind: "openapi",
      operationId: "Collaboration.Comments.GetPageComments",
    } as any,
    method: "GET",
    route: "/pages/:pageId/comments",
    async handle({ params, store }) {
      const page = store.getPage(params.pageId);
      if (!page) return notFound("Page not found");

      const comments = store.getPageComments(params.pageId);
      return ok<CommentDtoApi[]>(
        comments.map((c) => ({
          id: c.id,
          userId: c.userId,
          contentMd: c.contentMd,
          createdAt: c.createdAt,
          isEdited: !!c.updatedAt,
          resolvedAt: c.resolvedAt ?? null,
          anchor: c.anchor ?? null,
          reactions: pageCommentReactions(store, c.id),
        })),
      );
    },
  }),

  // ─── GET /pages/:pageId/comments/page ───────────────────────────────────

  // The mock holds a page's comments in one list, so the first page is the whole thread and has no next cursor.
  defineMockOperation<
    { pageId: string },
    never,
    { items: CommentDtoApi[]; nextCursor: string | null }
  >({
    id: "docs.comments.listPage",
    contract: {
      kind: "openapi",
      operationId: "Collaboration.Comments.GetPageCommentsPage",
    } as any,
    method: "GET",
    route: "/pages/:pageId/comments/page",
    async handle({ params, store }) {
      const page = store.getPage(params.pageId);
      if (!page) return notFound("Page not found");

      const comments = store.getPageComments(params.pageId);
      return ok({
        items: comments.map((c) => ({
          id: c.id,
          userId: c.userId,
          contentMd: c.contentMd,
          createdAt: c.createdAt,
          isEdited: !!c.updatedAt,
          resolvedAt: c.resolvedAt ?? null,
          anchor: c.anchor ?? null,
          reactions: pageCommentReactions(store, c.id),
        })),
        nextCursor: null,
      });
    },
  }),

  // ─── POST /pages/:pageId/comments ───────────────────────────────────────

  defineMockOperation<
    { pageId: string },
    {
      contentMd?: string | null;
      parentCommentId?: string | null;
      mentionedUserIds?: string[] | null;
      anchor?: {
        blockId: string;
        quote: string;
        start: number;
        end: number;
      } | null;
    },
    string
  >({
    id: "docs.comments.create",
    contract: {
      kind: "openapi",
      operationId: "Collaboration.Comments.CreatePageComment",
    } as any,
    method: "POST",
    route: "/pages/:pageId/comments",
    async handle({ params, body, store }) {
      const data = body ?? {};
      const page = store.getPage(params.pageId);
      if (!page) return notFound("Page not found");
      const anchor = data.anchor ?? undefined;
      // Mirrors Collaboration: a top-level comment may quote a range of one
      // live block of this page; the quote is exactly as long as its range.
      if (anchor) {
        const invalid =
          data.parentCommentId ||
          !anchor.quote?.trim() ||
          anchor.quote.length > 500 ||
          anchor.start < 0 ||
          anchor.end <= anchor.start ||
          anchor.end > 20000 ||
          anchor.end - anchor.start !== anchor.quote.length ||
          !store
            .getPageBlocks(params.pageId)
            .some((block) => block.id === anchor.blockId);
        if (invalid) {
          return {
            status: 400,
            body: {
              title: "The comment anchor is not valid.",
              status: 400,
              errorCode: "Collaboration_Comment_AnchorInvalid",
            },
          } as unknown as MockHttpResult<string>;
        }
      }
      const comment = store.createPageComment(
        params.pageId,
        "usr-m-00001",
        data.contentMd ?? "",
        undefined,
        anchor,
        data.mentionedUserIds ?? undefined,
      );
      return created<string>(comment.id);
    },
  }),

  // ─── POST /comments/:commentId/resolve ──────────────────────────────────

  defineMockOperation<{ commentId: string }, never, void>({
    id: "docs.comments.resolve",
    contract: {
      kind: "openapi",
      operationId: "Collaboration.Comments.Resolve",
    } as any,
    method: "POST",
    route: "/comments/:commentId/resolve",
    async handle({ params, store }) {
      if (!store.resolvePageComment(params.commentId)) {
        return notFound("Comment not found");
      }
      return ok<void>(undefined);
    },
  }),

  // ─── POST /comments/:commentId/reopen ───────────────────────────────────

  defineMockOperation<{ commentId: string }, never, void>({
    id: "docs.comments.reopen",
    contract: {
      kind: "openapi",
      operationId: "Collaboration.Comments.Reopen",
    } as any,
    method: "POST",
    route: "/comments/:commentId/reopen",
    async handle({ params, store }) {
      if (!store.reopenPageComment(params.commentId)) {
        return notFound("Comment not found");
      }
      return ok<void>(undefined);
    },
  }),
  // ─── PUT / DELETE /pages/:pageId/comments/:commentId/reactions/:emoji ───

  ...(["PUT", "DELETE"] as const).map((method) =>
    defineMockOperation<
      { pageId: string; commentId: string; emoji: string },
      never,
      void
    >({
      id:
        method === "PUT"
          ? "docs.comments.reaction.add"
          : "docs.comments.reaction.remove",
      contract: {
        kind: "openapi",
        operationId:
          method === "PUT"
            ? "Collaboration.Comments.AddPageCommentReaction"
            : "Collaboration.Comments.RemovePageCommentReaction",
      } as any,
      method,
      route: "/pages/:pageId/comments/:commentId/reactions/:emoji",
      async handle({ params, store }) {
        const page = store.getPage(params.pageId);
        if (!page || page.trashedAt) return notFound("Page not found");
        // The comment must sit on this page: an id cannot borrow another page.
        const onPage = store
          .getPageComments(params.pageId)
          .some((comment) => comment.id === params.commentId);
        if (!onPage) return notFound("Comment not found");
        const emoji = decodeURIComponent(params.emoji);
        if (!PAGE_REACTION_PALETTE.includes(emoji))
          return {
            status: 400,
            body: {
              message: "Validation failed",
              errors: { emoji: ["Emoji is not in the palette."] },
            },
          } as never;
        setPageCommentReaction(
          store,
          params.commentId,
          store.getCurrentUser().id,
          emoji,
          method === "PUT",
        );
        return ok<void>(undefined);
      },
    }),
  ),
];
