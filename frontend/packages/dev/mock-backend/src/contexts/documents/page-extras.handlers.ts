/**
 * Documents: reads and writes beyond the generated contract (gap
 * `CTR-GAP-DOCS-PAGE-EXT`, see docs/superpowers/be-blockers-2026-10.md,
 * "BE requirement from FE: Docs").
 *
 * Operations:
 *   docs.pages.permissions   GET  /resources/documents.page/:pageId/permissions
 *
 * Backlinks (`Documents.Pages.GetPageBacklinks`) are served by the pages
 * handlers' neighbour below: they follow the producer's contract.
 */
import { defineMockOperation } from "../../operations/types";
import { notFound, ok } from "../../transport/create-response";
import { readBlockBody } from "./block-body";
import {
  mentionLimit,
  pageMentionSuggestions,
} from "../../state/mock-mention-suggestions";
import {
  INVOICE_BACKLINKS,
  INVOICE_DOC_ID,
  INVOICE_PERMISSIONS,
} from "../../state/mock-docs-invoice";

const LEVEL_NAME = {
  manage: "Manager",
  edit: "Editor",
  comment: "Commenter",
  view: "Viewer",
} as const;

export const pageExtrasOperations = [
  // GET /pages/:pageId/mention-suggestions: who a page can mention (only people who see the page).
  defineMockOperation<{ pageId: string }, never, unknown>({
    id: "collaboration.pages.mentionSuggestions",
    contract: {
      kind: "openapi",
      operationId: "Collaboration.Mentions.GetPageMentionSuggestions",
    } as any,
    method: "GET",
    route: "/pages/:pageId/mention-suggestions",
    async handle({ params, query, store }) {
      if (!store.getPage(params.pageId)) return notFound("Page not found");
      return ok(
        pageMentionSuggestions(
          store,
          query.query ?? "",
          mentionLimit(query.limit),
        ),
      );
    },
  }),

  // `Governance.ResourcePermissions.Get` of a page: the grants the share dialog lists. The invoice page has the
  // mockup's rows; any other page has its creator as Manager (the producer grants it on create).
  defineMockOperation<
    { resourceType: string; resourceId: string },
    never,
    unknown
  >({
    id: "docs.pages.permissions",
    contract: {
      kind: "openapi",
      operationId: "Governance.ResourcePermissions.Get",
    } as any,
    method: "GET",
    route: "/resources/:resourceType/:resourceId/permissions",
    async handle({ params, store }) {
      if (params.resourceType !== "documents.page") return notFound();
      const page = store.getPage(params.resourceId);
      if (!page) return notFound("Page not found");
      if (page.id === INVOICE_DOC_ID)
        return ok(
          INVOICE_PERMISSIONS.map((entry) => ({
            id: entry.id,
            subjectType: entry.kind === "team" ? "Team" : "User",
            subjectId: entry.userId ?? entry.id,
            level: LEVEL_NAME[entry.level],
            isRevoked: false,
          })),
        );
      const creator = store
        .getPageHistory(page.id)
        .find((entry) => entry.action === "created_page");
      return ok(
        creator
          ? [
              {
                id: `perm-${page.id}`,
                subjectType: "User",
                subjectId: creator.actorId,
                level: "Manager",
                isRevoked: false,
              },
            ]
          : [],
      );
    },
  }),

  // `Documents.Pages.GetPageBacklinks`: the pages that name this page, found
  // the way the producer derives them (a page reference block or a page mention).
  defineMockOperation<{ pageId: string }, never, unknown>({
    id: "docs.pages.backlinks",
    contract: {
      kind: "openapi",
      operationId: "Documents.Pages.GetPageBacklinks",
    },
    method: "GET",
    route: "/pages/:pageId/backlinks",
    async handle({ params, store }) {
      const page = store.getPage(params.pageId);
      if (!page || page.trashedAt) return notFound("Page not found");
      const ids = new Set<string>(
        page.id === INVOICE_DOC_ID ? INVOICE_BACKLINKS.docIds : [],
      );
      for (const other of store.getPages(page.workspaceId)) {
        if (other.id === page.id) continue;
        const names = store.getPageBlocks(other.id).some((block) => {
          try {
            const content = JSON.parse(block.properties || "{}") as {
              linkedPageId?: string;
              pageMentionIds?: string[];
            };
            return (
              content.linkedPageId === page.id ||
              readBlockBody(block).properties.pageId === page.id ||
              (content.pageMentionIds ?? []).includes(page.id)
            );
          } catch {
            return false;
          }
        });
        if (names) ids.add(other.id);
      }
      const docs = [...ids].flatMap((id) => {
        const doc = store.getPage(id);
        if (!doc || doc.trashedAt) return [];
        const spaceId =
          doc.spaceId &&
          store.spaces.accessFor(
            doc.spaceId,
            store.spaceViewer(doc.workspaceId),
          ) !== null
            ? doc.spaceId
            : null;
        return [
          { id: doc.id, title: doc.title, icon: doc.icon ?? "", spaceId },
        ];
      });
      return ok({ docs });
    },
  }),
];
