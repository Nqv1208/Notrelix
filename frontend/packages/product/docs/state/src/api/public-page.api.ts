import type { Block } from "@notrelix/docs-core";
import type {
  CreatedShareLinkDtoApi,
  PublicPageDtoApi,
  ShareLinkDtoApi,
} from "../dto";
import { mapBlock } from "../model/block.mapper";
import type { DocsApiClient, PageApiEndpoints } from "./page.api";

const PAGE_KIND = "documents.page";

/** A public link of a page as its Share dialog lists it: metadata only, the address is never read back. */
export interface PublicPageLink {
  readonly id: string;
  readonly createdAt: string | null;
  readonly expiresAt: string | null;
}

/** A page as a visitor with no sign-in reads it. */
export interface PublicPage {
  readonly title: string;
  readonly icon: string;
  readonly updatedAt: string | null;
  readonly blocks: readonly Block[];
}

/**
 * `Governance.ShareLinks.*` for one page's public links, and `Documents.PublicPages.Get` for the visitor. The raw
 * token comes back from `create` once; the server keeps only its digest, so the address cannot be shown again.
 */
export function createPublicPageApi(
  api: DocsApiClient,
  endpoints: PageApiEndpoints,
) {
  return {
    /** The open public links of the page (403 for a person who may not share it). */
    async list(pageId: string): Promise<PublicPageLink[]> {
      const links = await api.get<ShareLinkDtoApi[]>(
        endpoints.shareLinks.forResource(PAGE_KIND, pageId),
      );
      return links
        .filter((link) => link.accessMode === "Public")
        .map((link) => ({
          id: link.id,
          createdAt: link.createdAt ?? null,
          expiresAt: link.expiresAt ?? null,
        }));
    },

    /** Makes a read-only public link that ends after `days`; the returned token is the only copy there will be. */
    async create(pageId: string, days: number): Promise<string> {
      const expiresAt = new Date(Date.now() + days * 86_400_000).toISOString();
      const created = await api.post<CreatedShareLinkDtoApi>(
        endpoints.shareLinks.forResource(PAGE_KIND, pageId),
        { level: "Viewer", accessMode: "Public", expiresAt },
      );
      return created.rawToken;
    },

    /** Turns one link off at once. */
    async revoke(pageId: string, linkId: string): Promise<void> {
      await api.delete<void>(
        endpoints.shareLinks.detail(PAGE_KIND, pageId, linkId),
      );
    },

    /** Replaces the token of one open link: the old address dies at once and the new token is the only copy there will be. */
    async rotate(pageId: string, linkId: string): Promise<string> {
      const rotated = await api.post<CreatedShareLinkDtoApi>(
        endpoints.shareLinks.rotate(PAGE_KIND, pageId, linkId),
        {},
      );
      return rotated.rawToken;
    },

    /** The visitor's read, by token alone. A 404 is final: the link opens nothing. */
    async read(linkToken: string): Promise<PublicPage> {
      const dto = await api.get<PublicPageDtoApi>(
        endpoints.publicPages.detail(linkToken),
      );
      const now = new Date().toISOString();
      return {
        title: dto.title,
        icon: dto.icon,
        updatedAt: dto.updatedAt ?? null,
        blocks: dto.blocks.map((block, index) =>
          mapBlock(
            { ...block, pageId: "public", version: 1, createdAt: now },
            (index + 1) * 1000,
          ),
        ),
      };
    },
  };
}
