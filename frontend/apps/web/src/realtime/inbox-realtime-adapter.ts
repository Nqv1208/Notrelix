import type {
  ModuleRealtimeAdapter,
  RealtimeEnvelope,
} from "@notrelix/realtime";
import { INBOX_CHANGED_EVENT } from "@notrelix/features-workspace/core";
import { inboxChangedInvalidation } from "@notrelix/features-workspace/query/keys";

export { INBOX_CHANGED_EVENT };

/**
 * Inbox realtime adapter. A frame says only that the person's Inbox changed in
 * a workspace: the adapter never patches a cache, it marks the stale reads
 * (`inboxChangedInvalidation`); the mounted reads refetch over REST, where the
 * recipient check runs again.
 */
export function createInboxRealtimeAdapter(
  accountId: string | null,
): ModuleRealtimeAdapter {
  return {
    id: "inbox-adapter",
    supports(envelope: RealtimeEnvelope): boolean {
      return envelope.eventType === INBOX_CHANGED_EVENT;
    },
    async validateAndHandle(envelope, context): Promise<void> {
      if (!accountId) return;
      await context.invalidateQueries(
        inboxChangedInvalidation({
          accountId,
          frameWorkspaceId: envelope.workspaceId,
          openWorkspaceId: context.workspaceId,
        }),
      );
    },
  };
}
