import type { NotrelixClient } from "@notrelix/contracts";
import { endpoints } from "@notrelix/contracts";

/**
 * Where the viewer stopped reading an item's comments, and how many came
 * after (UC-COL-G14). The count is derived by the producer: comments by
 * someone else after the boundary.
 */
export interface ItemReadState {
  readonly lastReadCommentId: string | null;
  /** The boundary: the read comment's creation time; null when nothing was read yet. */
  readonly lastReadAt: string | null;
  readonly unreadCount: number;
}

interface ReadStateWire {
  lastReadCommentId?: string | null;
  lastReadAt?: string | null;
  unreadCount?: number;
}

/** `Collaboration.ReadStates.GetBoardItemReadState` / `MarkBoardItemCommentsRead`. */
export function createItemReadStateApi(client: NotrelixClient) {
  const api = client.api;
  return {
    async get(itemId: string): Promise<ItemReadState> {
      const dto = await api.get<ReadStateWire | null>(
        endpoints.boardItems.readState(itemId),
      );
      return {
        lastReadCommentId: dto?.lastReadCommentId ?? null,
        lastReadAt: dto?.lastReadAt ?? null,
        unreadCount: Math.max(0, dto?.unreadCount ?? 0),
      };
    },
    /** Marks read up to a comment; an older one leaves the boundary as it is. */
    async markRead(itemId: string, upToCommentId: string): Promise<void> {
      await api.put<void>(
        endpoints.boardItems.readState(itemId),
        { upToCommentId },
        { idempotencyKey: crypto.randomUUID() },
      );
    },
  };
}
