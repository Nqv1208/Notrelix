/**
 * Documents — Pages context handlers.
 *
 * Operations:
 *   pages.list       — GET /workspaces/:workspaceId/pages
 *   pages.detail     — GET /pages/:id
 *   pages.create     — POST /workspaces/:workspaceId/pages
 *   pages.update     — PATCH /pages/:id
 *   pages.archive    — POST /pages/:id/archive (to the trash)
 *   pages.restore    — POST /pages/:id/restore
 *   pages.trash      — GET /workspaces/:workspaceId/pages/trash
 *   pages.delete     — DELETE /pages/:id (a trashed page only)
 *   pages.move       — POST /pages/:pageId/move (Documents.Pages.Move)
 *   pages.moveToSpace — POST /pages/:pageId/move-to-space (Documents.Pages.MoveToSpace)
 *   pages.breadcrumb — GET /pages/:id/breadcrumb
 *   pages.blocks     — GET /pages/:id/blocks
 *
 * Plan: 06-HANDLERS-PROJECTIONS.md §Documents split
 * Note: contracts for page/block operations are from endpoints.pages.*
 */

import { defineMockOperation } from "../../operations/types";
import {
  ok,
  created,
  forbidden,
  noContent,
  notFound,
} from "../../transport/create-response";
import type { MockPageRecord } from "../../state/records";
import type { MockStore } from "../../state/mock-store";
import { accessAtLeast } from "../../state/mock-spaces";
import {
  preconditionFailed,
  targetSpaceDenied,
} from "../workspace/space-target";

// Inline DTO — aligns with endpoints.pages contract and @notrelix/docs-state
interface PageDtoApi {
  id: string;
  workspaceId: string;
  parentId?: string | null;
  title: string;
  /** Gap `CTR-GAP-DOCS-PAGE-EXT`: the short name the tree and the breadcrumb use. */
  navTitle?: string;
  icon?: string | null;
  coverImage?: string | null;
  position: number;
  depth: number;
  isTemplate: boolean;
  isArchived: boolean;
  publishedAt?: string | null;
  deadline?: string | null;
  createdAt: string;
  updatedAt?: string | null;
  /** The Page aggregate version (`PageDto.version`). */
  version: number;
  /** Masked when the caller cannot see the Space (GOV-029). */
  spaceId?: string | null;
  /** Gap `CTR-GAP-DOCS-PAGE-EXT`: the review state and who is on the page now. */
  status?: "draft" | "review" | "published";
  activeUserIds?: string[];
  /** A trashed page: when it went to the trash, and that the caller may restore it (the single-page read only). */
  trashedAt?: string;
  canEdit?: boolean;
  canRestore?: boolean;
  /** Names of the people on the page: who is on it, edited it or commented. */
  people?: { id: string; name: string }[];
}

interface BreadcrumbDtoApi {
  id: string;
  title: string;
  icon?: string | null;
}

function mapPageDto(p: MockPageRecord, store?: MockStore): PageDtoApi {
  const spaceId =
    p.spaceId &&
    store &&
    store.spaces.accessFor(p.spaceId, store.spaceViewer(p.workspaceId)) !== null
      ? p.spaceId
      : null;
  return {
    spaceId,
    id: p.id,
    workspaceId: p.workspaceId,
    parentId: p.parentId ?? null,
    title: p.title,
    ...(p.navTitle ? { navTitle: p.navTitle } : {}),
    icon: p.icon ?? null,
    coverImage: null,
    position: p.position ?? 0,
    depth: 0,
    isTemplate: false,
    isArchived: false,
    publishedAt: null,
    deadline: p.deadline ?? null,
    createdAt: p.createdAt,
    updatedAt: p.updatedAt,
    version: p.version ?? 1,
    status: p.status ?? "draft",
    activeUserIds: p.activeUserIds ?? [],
    people: store ? peopleOf(p, store) : [],
  };
}

/** The people a page names (active, editors, commenters) with their names. */
function peopleOf(
  page: MockPageRecord,
  store: MockStore,
): { id: string; name: string }[] {
  const ids = new Set<string>([
    ...(page.activeUserIds ?? []),
    ...store.getPageHistory(page.id).map((entry) => entry.actorId),
    ...store.getPageComments(page.id).map((comment) => comment.userId),
  ]);
  return [...ids].flatMap((id) => {
    const user = store.getUser(id);
    return user ? [{ id, name: user.name }] : [];
  });
}

export const pagesOperations = [
  // ─── GET /workspaces/:workspaceId/pages ───────────────────────────────────

  defineMockOperation<
    { workspaceId: string },
    never,
    { items: PageDtoApi[]; nextCursor: string | null }
  >({
    id: "pages.list",
    contract: {
      kind: "openapi",
      operationId: "Documents.Pages.ListWorkspacePages",
    },
    method: "GET",
    route: "/workspaces/:workspaceId/pages",
    async handle({ params, query, store }) {
      const pages = store.getPages(params.workspaceId);
      // Where a page sits: its parent's title, for a parent in this same list.
      const titles = new Map(pages.map((page) => [page.id, page.title]));
      // The producer's cursor is opaque; here it is the offset of the next row.
      const limit = Math.min(Number(query.limit) || 50, 200);
      const from = Number(query.cursor) || 0;
      return ok({
        items: pages.slice(from, from + limit).map((page) => ({
          ...mapPageDto(page, store),
          parentTitle: (page.parentId && titles.get(page.parentId)) || null,
        })),
        nextCursor: from + limit < pages.length ? String(from + limit) : null,
      });
    },
  }),

  // ─── GET /workspaces/:workspaceId/pages/trash ─────────────────────────────

  defineMockOperation<
    { workspaceId: string },
    never,
    { items: PageDtoApi[]; nextCursor: string | null }
  >({
    id: "pages.trash",
    contract: {
      kind: "openapi",
      operationId: "Documents.Pages.ListTrashedPages",
    },
    method: "GET",
    route: "/workspaces/:workspaceId/pages/trash",
    async handle({ params, query, store }) {
      if (!store.isCurrentMemberOf(params.workspaceId))
        return notFound("Workspace not found");
      // The producer's cursor is opaque; here it is the offset of the next row.
      const limit = Math.min(Number(query.limit) || 50, 200);
      const from = Number(query.cursor) || 0;
      const rows = store.getTrashedPages(params.workspaceId);
      return ok({
        items: rows
          .slice(from, from + limit)
          .map((page) => mapPageDto(page, store)),
        nextCursor: from + limit < rows.length ? String(from + limit) : null,
      });
    },
  }),

  // ─── GET /pages/:id ───────────────────────────────────────────────────────

  defineMockOperation<{ id: string }, never, PageDtoApi>({
    id: "pages.detail",
    contract: { kind: "openapi", operationId: "Documents.Pages.GetPage" },
    method: "GET",
    route: "/pages/:id",
    async handle({ params, store }) {
      const page = store.getPage(params.id);
      if (!page) return notFound("Page not found");
      // A trashed page stays readable: it carries when it went to the trash and may be restored, never edited.
      return ok<PageDtoApi>(
        page.trashedAt
          ? {
              ...mapPageDto(page, store),
              trashedAt: page.trashedAt,
              canEdit: false,
              canRestore: true,
            }
          : mapPageDto(page, store),
      );
    },
  }),

  // ─── Live editing is off in the mock: every page is edited classically ────

  defineMockOperation<{ id: string }, never, never>({
    id: "pages.collab.enable",
    contract: {
      kind: "openapi",
      operationId: "Documents.Collab.EnableLiveEditing",
    },
    method: "POST",
    route: "/pages/:id/collab/enable",
    async handle() {
      return notFound("Page not found");
    },
  }),

  defineMockOperation<{ id: string }, never, never>({
    id: "pages.collab.ticket",
    contract: { kind: "openapi", operationId: "Documents.Collab.IssueTicket" },
    method: "POST",
    route: "/pages/:id/collab-ticket",
    async handle() {
      return notFound("Page not found");
    },
  }),

  // ─── POST /workspaces/:workspaceId/pages ──────────────────────────────────

  defineMockOperation<
    { workspaceId: string },
    {
      title?: string;
      icon?: string;
      parentId?: string;
      spaceId?: string | null;
    },
    string
  >({
    id: "pages.create",
    contract: { kind: "openapi", operationId: "Documents.Pages.CreatePage" },
    method: "POST",
    route: "/workspaces/:workspaceId/pages",
    async handle({ params, body, store }) {
      const data = body ?? {};
      const spaceId = data.spaceId ?? null;
      if (spaceId) {
        // GOV-028: CreatePage on the Space (Editor); a nested page follows
        // its parent's Space instead (SpaceId with ParentId is invalid).
        if (data.parentId) {
          return {
            status: 422,
            body: {
              message: "Validation failed",
              code: "VALIDATION_ERROR",
              errors: {
                SpaceId: ["A nested page follows its parent's space."],
              },
            },
          };
        }
        const access = store.spaces.getSpace(spaceId)
          ? store.spaces.accessFor(
              spaceId,
              store.spaceViewer(params.workspaceId),
            )
          : null;
        if (access === null) return notFound();
        if (!accessAtLeast(access, "Editor"))
          return {
            status: 403,
            body: { message: "Forbidden", code: "FORBIDDEN" },
          };
      }
      const page = store.createPage(params.workspaceId, { ...data, spaceId });
      // Like the producer (`ToCreatedResult`): 201 with the new page id; the
      // client then reads the page (`@notrelix/docs-state` `create`).
      return created<string>(page.id);
    },
  }),

  // ─── PATCH /pages/:id ─────────────────────────────────────────────────────

  defineMockOperation<
    { id: string },
    { title?: string; expectedVersion?: number },
    PageDtoApi
  >({
    id: "pages.update",
    contract: { kind: "openapi", operationId: "Documents.Pages.UpdatePage" },
    method: "PATCH",
    route: "/pages/:id",
    async handle({ params, body, store }) {
      const page = store.getPage(params.id);
      if (!page || page.trashedAt) return notFound("Page not found");
      // UpdatePage needs an Editor: guests never rename here.
      if (store.getCurrentMemberRole(page.workspaceId) === "guest")
        return notFound("Page not found");
      // The producer requires the version the editor read.
      if (typeof body?.expectedVersion !== "number")
        return {
          status: 400,
          body: {
            message: "Validation failed",
            code: "VALIDATION_ERROR",
            errors: { ExpectedVersion: ["ExpectedVersion is required."] },
          },
        };
      const { title } = body;
      switch (store.updatePage(params.id, { title }, body.expectedVersion)) {
        case "not-found":
          return notFound("Page not found");
        case "stale":
          return preconditionFailed();
        case "ok":
          return ok<PageDtoApi>(mapPageDto(store.getPage(params.id)!));
      }
    },
  }),

  // ─── POST /pages/:id/archive and /restore ─────────────────────────────────

  defineMockOperation<{ id: string }, never, void>({
    id: "pages.archive",
    contract: { kind: "openapi", operationId: "Documents.Pages.ArchivePage" },
    method: "POST",
    route: "/pages/:id/archive",
    async handle({ params, store }) {
      const page = store.getPage(params.id);
      if (!page || page.trashedAt) return notFound("Page not found");
      if (store.getCurrentMemberRole(page.workspaceId) === "guest")
        return forbidden();
      store.setPageTrashed(params.id, true);
      return noContent();
    },
  }),

  defineMockOperation<{ id: string }, never, void>({
    id: "pages.restore",
    contract: { kind: "openapi", operationId: "Documents.Pages.RestorePage" },
    method: "POST",
    route: "/pages/:id/restore",
    async handle({ params, store }) {
      const page = store.getPage(params.id);
      if (!page || !page.trashedAt) return notFound("Page not found");
      if (store.getCurrentMemberRole(page.workspaceId) === "guest")
        return forbidden();
      store.setPageTrashed(params.id, false);
      return noContent();
    },
  }),

  // ─── DELETE /pages/:id ────────────────────────────────────────────────────

  defineMockOperation<{ id: string }, never, void>({
    id: "pages.delete",
    contract: { kind: "openapi", operationId: "Documents.Pages.DeletePage" },
    method: "DELETE",
    route: "/pages/:id",
    async handle({ params, store }) {
      const page = store.getPage(params.id);
      if (!page) return notFound("Page not found");
      if (store.getCurrentMemberRole(page.workspaceId) === "guest")
        return forbidden();
      // The producer's Documents_Page_NotInTrash rule: only a trashed page is deleted.
      if (!page.trashedAt)
        return {
          status: 400,
          body: {
            type: "https://docs.notrelix.com/problems/business_rule-violation",
            title: "Business rule violation",
            status: 400,
            detail: "A page must be in the trash before it is deleted.",
            errorCode: "business_rule.violation",
          },
        };
      store.deletePage(params.id);
      return ok<void>(undefined);
    },
  }),

  // ─── POST /pages/:pageId/move ─────────────────────────────────────────────

  defineMockOperation<
    { pageId: string },
    { parentId?: string | null; expectedVersion?: number },
    void
  >({
    id: "pages.move",
    contract: { kind: "openapi", operationId: "Documents.Pages.Move" },
    method: "POST",
    route: "/pages/:pageId/move",
    async handle({ params, body, store }) {
      const page = store.getPage(params.pageId);
      if (!page || !store.isCurrentMemberOf(page.workspaceId))
        return notFound("Page not found");
      // UpdatePage on the page (guests never move pages here).
      if (store.getCurrentMemberRole(page.workspaceId) === "guest")
        return notFound("Page not found");
      switch (
        store.movePage(page.id, body?.parentId ?? null, body?.expectedVersion)
      ) {
        case "ok":
          return noContent();
        case "not-found":
          return notFound("Page not found");
        case "stale":
          return preconditionFailed();
        case "invalid":
          // The producer's Documents_PageTree_* rules (cycle, nesting limit).
          return {
            status: 400,
            body: {
              type: "https://docs.notrelix.com/problems/business_rule-violation",
              title: "Business rule violation",
              status: 400,
              detail:
                "A page cannot go inside itself or nest deeper than 10 levels.",
              errorCode: "business_rule.violation",
            },
          };
      }
    },
  }),

  // ─── POST /pages/:pageId/move-to-space (GOV-028) ─────────────────────────

  defineMockOperation<
    { pageId: string },
    { spaceId?: string | null; expectedVersion?: number },
    void
  >({
    id: "pages.moveToSpace",
    contract: { kind: "openapi", operationId: "Documents.Pages.MoveToSpace" },
    method: "POST",
    route: "/pages/:pageId/move-to-space",
    async handle({ params, body, store }) {
      const page = store.getPage(params.pageId);
      if (!page || !store.isCurrentMemberOf(page.workspaceId))
        return notFound("Page not found");
      // UpdatePage on the source (guests never update pages here).
      if (store.getCurrentMemberRole(page.workspaceId) === "guest")
        return forbidden();
      const target = body?.spaceId ?? null;
      const denied = targetSpaceDenied(store, page.workspaceId, target);
      if (denied) return denied;
      switch (store.placePage(page.id, target, body?.expectedVersion)) {
        case "ok":
          return noContent();
        case "not-found":
          return notFound("Page not found");
        case "nested":
          // The producer's Documents_Page_NestedPageFollowsRootSpace rule.
          return {
            status: 400,
            body: {
              type: "https://docs.notrelix.com/problems/business_rule-violation",
              title: "Business rule violation",
              status: 400,
              detail: "A nested page follows the Space of its root page.",
              errorCode: "business_rule.violation",
            },
          };
        case "stale":
          return preconditionFailed();
      }
    },
  }),

  // ─── GET /pages/:id/breadcrumb ────────────────────────────────────────────

  defineMockOperation<{ id: string }, never, BreadcrumbDtoApi[]>({
    id: "pages.breadcrumb",
    contract: {
      kind: "openapi",
      operationId: "Documents.Pages.GetPageBreadcrumb",
    },
    method: "GET",
    route: "/pages/:id/breadcrumb",
    async handle({ params, store }) {
      const page = store.getPage(params.id);
      if (!page) return notFound("Page not found");
      // From the root page down to this one, by their navigation labels.
      const chain: MockPageRecord[] = [];
      for (
        let current: MockPageRecord | undefined = page;
        current && chain.length < 12;
        current = current.parentId ? store.getPage(current.parentId) : undefined
      ) {
        chain.unshift(current);
      }
      return ok<BreadcrumbDtoApi[]>(
        chain.map((entry) => ({
          id: entry.id,
          title: entry.navTitle ?? entry.title,
          icon: entry.icon ?? null,
        })),
      );
    },
  }),
];
