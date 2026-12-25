import { useQueryClient } from "@tanstack/react-query";
import { sendInItemLine } from "./card-command";
import { neededVersion } from "./seen-version";

/**
 * Sends a write to an item after the person's earlier ones to it (complete,
 * reopen, restore). `seenVersion` is the version the item showed when the
 * person acted; `send` gets the one to name.
 */
export function useItemLineWrite(boardId: string, workspaceId: string) {
  const queryClient = useQueryClient();
  return async <T>(
    cardId: string,
    seenVersion: number | null | undefined,
    send: (expectedVersion: number) => Promise<T>,
  ): Promise<T> =>
    sendInItemLine(
      queryClient,
      {
        workspaceId,
        boardId,
        cardId,
        seenVersion: neededVersion(seenVersion, cardId),
      },
      send,
    );
}
