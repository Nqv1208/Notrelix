import { useCallback, useState } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { hapticError, hapticSuccess } from "@notrelix/ui-mobile";
import {
  newIdempotencyKey,
  useWorkManagementServices,
  wmQueryKeys,
} from "@notrelix/work-management-state";
import { useWorkHost } from "../host/work-host";

export interface OutboxComment {
  readonly key: string;
  readonly body: string;
  readonly mentionUserIds: readonly string[];
  readonly status: "sending" | "failed";
}

/** Comments being sent: shown at the end of the thread until the server has them. */
export function useCommentComposer(itemId: string) {
  const { workspaceId } = useWorkHost();
  const { comments } = useWorkManagementServices();
  const queryClient = useQueryClient();
  const [outbox, setOutbox] = useState<readonly OutboxComment[]>([]);

  const post = useCallback(
    async (entry: OutboxComment) => {
      setOutbox((list) =>
        list.map((c) =>
          c.key === entry.key ? { ...c, status: "sending" } : c,
        ),
      );
      try {
        await comments.createCardUpdate({
          cardId: itemId,
          body: entry.body,
          mentionUserIds: [...entry.mentionUserIds],
          attachmentIds: [],
          // The same key on a retry, so a reply lost on the way is not posted twice.
          idempotencyKey: entry.key,
        });
        hapticSuccess();
        await Promise.all([
          queryClient.invalidateQueries({
            queryKey: wmQueryKeys.cardUpdates(workspaceId, itemId),
          }),
          queryClient.invalidateQueries({
            queryKey: wmQueryKeys.cardDetail(workspaceId, itemId),
          }),
        ]);
        setOutbox((list) => list.filter((c) => c.key !== entry.key));
      } catch {
        hapticError();
        setOutbox((list) =>
          list.map((c) =>
            c.key === entry.key ? { ...c, status: "failed" } : c,
          ),
        );
      }
    },
    [comments, itemId, queryClient, workspaceId],
  );

  const send = useCallback(
    (body: string, mentionUserIds: readonly string[]) => {
      const entry: OutboxComment = {
        key: newIdempotencyKey(),
        body: body.trim(),
        mentionUserIds,
        status: "sending",
      };
      if (!entry.body) return;
      setOutbox((list) => [...list, entry]);
      void post(entry);
    },
    [post],
  );

  const retry = useCallback(
    (key: string) => {
      const entry = outbox.find((c) => c.key === key);
      if (entry) void post(entry);
    },
    [outbox, post],
  );

  const discard = useCallback(
    (key: string) => setOutbox((list) => list.filter((c) => c.key !== key)),
    [],
  );

  return { outbox, send, retry, discard };
}
