import type { DocsApiClient, PageApiEndpoints } from "./page.api";

/**
 * Where the viewer stopped reading a page's comments, and how many came after
 * (UC-COL-G14). The count is derived by the producer: comments by someone else
 * after the boundary.
 */
export interface PageReadState {
  readonly lastReadCommentId: string | null;
  /** When the comment read up to was written; the "read up to here" line sits after it. */
  readonly lastReadAt: string | null;
  readonly unreadCount: number;
}

interface ReadStateWire {
  lastReadCommentId?: string | null;
  lastReadAt?: string | null;
  unreadCount?: number;
}

/** `Collaboration.ReadStates.GetPageReadState` / `MarkPageCommentsRead`. */
export function createPageReadStateApi(
  api: DocsApiClient,
  endpoints: PageApiEndpoints,
) {
  return {
    async get(pageId: string): Promise<PageReadState> {
      const dto = await api.get<ReadStateWire | null>(
        endpoints.pages.readState(pageId),
      );
      return {
        lastReadCommentId: dto?.lastReadCommentId ?? null,
        lastReadAt: dto?.lastReadAt ?? null,
        unreadCount: Math.max(0, dto?.unreadCount ?? 0),
      };
    },
    /** Marks read up to a comment; an older one leaves the boundary as it is. */
    async markRead(pageId: string, upToCommentId: string): Promise<void> {
      if (!api.put) throw new Error("This client cannot mark comments read.");
      await api.put<void>(
        endpoints.pages.readState(pageId),
        { upToCommentId },
        { idempotencyKey: crypto.randomUUID() },
      );
    },
  };
}
