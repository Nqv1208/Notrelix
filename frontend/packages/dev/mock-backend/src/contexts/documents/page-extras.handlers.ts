/**
 * Documents: reads and writes beyond the generated contract (gap
 * `CTR-GAP-DOCS-PAGE-EXT`, see docs/superpowers/be-blockers-2026-10.md,
 * "BE requirement from FE: Docs").
 *
 * Operations:
 *   docs.pages.permissions   GET  /resources/documents.page/:pageId/permissions
 *   docs.pages.shareLinks.*  GET, POST /resources/documents.page/:pageId/share-links, DELETE .../:shareLinkId
 *
 * Backlinks (`Documents.Pages.GetPageBacklinks`) are served by the pages
 * handlers' neighbour below: they follow the producer's contract.
 */
import { defineMockOperation } from "../../operations/types";
import {
  created,
  forbidden,
  noContent,
  notFound,
  ok,
  validationError,
} from "../../transport/create-response";
import { isoOfMs } from "../../state/clock";
import type { MockStore } from "../../state/mock-store";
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

/** A page's public links, kept per store (a fresh mock session starts with none). Only the token's digest would be stored. */
interface MockShareLink {
  readonly id: string;
  readonly workspaceId: string;
  readonly pageId: string;
  readonly accessMode: "Public" | "WorkspaceOnly";
  readonly createdAt: string;
  readonly expiresAt: string;
  enabled: boolean;
  /** Counts the tokens issued for this link; the server keeps only the newest digest. */
  tokenSerial: number;
}

const shareLinks = new WeakMap<object, MockShareLink[]>();

function shareLinksOf(store: object): MockShareLink[] {
  let list = shareLinks.get(store);
  if (!list) {
    list = [];
    shareLinks.set(store, list);
  }
  return list;
}

const PAGE_KIND = "documents.page";

/** The grants given on a page through the Share dialog, kept per store: one per person, at the level chosen. */
interface MockPageGrant {
  readonly id: string;
  readonly pageId: string;
  readonly subjectId: string;
  level: string;
}

const pageGrants = new WeakMap<object, MockPageGrant[]>();

function pageGrantsOf(store: object): MockPageGrant[] {
  let list = pageGrants.get(store);
  if (!list) {
    list = [];
    pageGrants.set(store, list);
  }
  return list;
}

const GRANTABLE = ["Viewer", "Commenter", "Editor", "Manager"] as const;

/**
 * `Governance.ResourcePermissions.Grant` of a page: the grant is kept at the level the body names (a second grant to
 * the same person changes it), an unknown level or subject kind is a validation error, a guest may not share.
 */
export function grantPagePermission(
  store: MockStore,
  params: { resourceType: string; resourceId: string },
  body: { subjectType?: string; subjectId?: string; level?: string } | null,
) {
  const { page, refusal } = sharablePage(store, params);
  if (!page) return refusal;
  const level = GRANTABLE.find((candidate) => candidate === body?.level);
  if (!level) return validationError({ level: ["Unknown permission."] });
  if (body?.subjectType !== "User")
    return validationError({ subjectType: ["Unknown subject."] });
  const subjectId = body?.subjectId ?? "";
  if (subjectId === "")
    return validationError({ subjectId: ["A person is required."] });
  const list = pageGrantsOf(store);
  const existing = list.find(
    (grant) => grant.pageId === page.id && grant.subjectId === subjectId,
  );
  if (existing) existing.level = level;
  else
    list.push({
      id: `perm-${page.id}-${subjectId}`,
      pageId: page.id,
      subjectId,
      level,
    });
  return noContent();
}

/** The page the route names, or the refusal the producer gives: another kind or an unknown page is NotFound, a guest may not share. */
function sharablePage(
  store: MockStore,
  params: { resourceType: string; resourceId: string },
) {
  if (params.resourceType !== PAGE_KIND) return { refusal: notFound() };
  const page = store.getPage(params.resourceId);
  if (!page || page.trashedAt) return { refusal: notFound("Page not found") };
  if (store.getCurrentMemberRole(page.workspaceId) === "guest")
    return { refusal: forbidden() };
  return { page };
}

const toShareLinkDto = (link: MockShareLink) => ({
  id: link.id,
  workspaceId: link.workspaceId,
  resourceKind: PAGE_KIND,
  resourceId: link.pageId,
  accessMode: link.accessMode,
  level: "Viewer",
  isEnabled: link.enabled,
  expiresAt: link.expiresAt,
  createdAt: link.createdAt,
});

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
      const given = pageGrantsOf(store)
        .filter((grant) => grant.pageId === page.id)
        .map((grant) => ({
          id: grant.id,
          subjectType: "User",
          subjectId: grant.subjectId,
          level: grant.level,
          isRevoked: false,
        }));
      // A person granted through the dialog replaces the seeded row of the same person.
      type Row = (typeof given)[number];
      const withGiven = (rows: Row[]): Row[] => [
        ...rows.filter(
          (row) =>
            !given.some(
              (grant) =>
                row.subjectType === "User" && row.subjectId === grant.subjectId,
            ),
        ),
        ...given,
      ];
      if (page.id === INVOICE_DOC_ID)
        return ok(
          withGiven(
            INVOICE_PERMISSIONS.map((entry) => ({
              id: entry.id,
              subjectType: entry.kind === "team" ? "Team" : "User",
              subjectId: entry.userId ?? entry.id,
              level: LEVEL_NAME[entry.level],
              isRevoked: false,
            })),
          ),
        );
      const creator = store
        .getPageHistory(page.id)
        .find((entry) => entry.action === "created_page");
      return ok(
        withGiven(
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
        ),
      );
    },
  }),

  // `Governance.ShareLinks.List` of a page: its open (enabled, unexpired) links, newest first, never the token.
  defineMockOperation<
    { resourceType: string; resourceId: string },
    never,
    unknown
  >({
    id: "docs.pages.shareLinks.list",
    contract: {
      kind: "openapi",
      operationId: "Governance.ShareLinks.List",
    },
    method: "GET",
    route: "/resources/:resourceType/:resourceId/share-links",
    async handle({ params, store }) {
      const { page, refusal } = sharablePage(store, params);
      if (!page) return refusal;
      const now = store.getClock().now().getTime();
      return ok(
        shareLinksOf(store)
          .filter(
            (link) =>
              link.pageId === page.id &&
              link.enabled &&
              Date.parse(link.expiresAt) > now,
          )
          .sort((a, b) => b.createdAt.localeCompare(a.createdAt))
          .map(toShareLinkDto),
      );
    },
  }),

  // `Governance.ShareLinks.Create`: a read-only link that needs a future expiry and the workspace switch on; the raw token is returned once.
  defineMockOperation<
    { resourceType: string; resourceId: string },
    { level?: string; accessMode?: string; expiresAt?: string | null },
    unknown
  >({
    id: "docs.pages.shareLinks.create",
    contract: {
      kind: "openapi",
      operationId: "Governance.ShareLinks.Create",
    },
    method: "POST",
    route: "/resources/:resourceType/:resourceId/share-links",
    async handle({ params, body, store }) {
      const { page, refusal } = sharablePage(store, params);
      if (!page) return refusal;
      if (!store.getWorkspaceSettings(page.workspaceId).allowPublicSharing)
        return validationError({
          resource: ["Share links are turned off for this workspace."],
        });
      const now = store.getClock().now();
      const expiresAt = body?.expiresAt ? Date.parse(body.expiresAt) : NaN;
      if (Number.isNaN(expiresAt))
        return validationError({
          expiresAt: ["A share link needs an expiry."],
        });
      if (expiresAt <= now.getTime())
        return validationError({
          expiresAt: ["A share link cannot expire in the past."],
        });
      if (expiresAt > now.getTime() + 90 * 86_400_000)
        return validationError({
          expiresAt: ["A share link can last at most 90 days."],
        });
      const link: MockShareLink = {
        id: store.nextId("share-link"),
        workspaceId: page.workspaceId,
        pageId: page.id,
        accessMode: body?.accessMode === "Public" ? "Public" : "WorkspaceOnly",
        createdAt: now.toISOString(),
        expiresAt: isoOfMs(expiresAt),
        enabled: true,
        tokenSerial: 1,
      };
      shareLinksOf(store).push(link);
      return created({
        shareLink: toShareLinkDto(link),
        rawToken: `mock-link-token-${link.id}-${link.tokenSerial}`,
      });
    },
  }),

  // `Governance.ShareLinks.Rotate`: replaces the token of an open link of this page (the old one dies at once, the expiry stays); a link that is off, past its expiry or another page's is NotFound.
  defineMockOperation<
    { resourceType: string; resourceId: string; shareLinkId: string },
    never,
    unknown
  >({
    id: "docs.pages.shareLinks.rotate",
    contract: {
      kind: "openapi",
      operationId: "Governance.ShareLinks.Rotate",
    },
    method: "POST",
    route:
      "/resources/:resourceType/:resourceId/share-links/:shareLinkId/rotate",
    async handle({ params, store }) {
      const { page, refusal } = sharablePage(store, params);
      if (!page) return refusal;
      const link = shareLinksOf(store).find(
        (item) => item.id === params.shareLinkId && item.pageId === page.id,
      );
      if (
        !link ||
        !link.enabled ||
        Date.parse(link.expiresAt) <= store.getClock().now().getTime()
      )
        return notFound("Share link not found");
      link.tokenSerial += 1;
      return ok({
        shareLink: toShareLinkDto(link),
        rawToken: `mock-link-token-${link.id}-${link.tokenSerial}`,
      });
    },
  }),

  // `Governance.ShareLinks.Disable`: turns one link of this page off at once; an already-off link is a no-op, another page's link is NotFound.
  defineMockOperation<
    { resourceType: string; resourceId: string; shareLinkId: string },
    never,
    unknown
  >({
    id: "docs.pages.shareLinks.disable",
    contract: {
      kind: "openapi",
      operationId: "Governance.ShareLinks.Disable",
    },
    method: "DELETE",
    route: "/resources/:resourceType/:resourceId/share-links/:shareLinkId",
    async handle({ params, store }) {
      const { page, refusal } = sharablePage(store, params);
      if (!page) return refusal;
      const link = shareLinksOf(store).find(
        (item) => item.id === params.shareLinkId && item.pageId === page.id,
      );
      if (!link) return notFound("Share link not found");
      link.enabled = false;
      return noContent();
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
