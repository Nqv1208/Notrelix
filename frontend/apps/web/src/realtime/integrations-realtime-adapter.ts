import { workspaceQueryKey } from "@notrelix/query";
import type { ModuleRealtimeAdapter } from "@notrelix/realtime";

export const INTEGRATIONS_CHANGED_EVENT = "integration.changed";

/** The root of the Integrations page's queries (`integrationsKeys.all`). */
export const integrationsRoot = (workspaceId: string): unknown[] => [
  ...workspaceQueryKey(workspaceId, "integrations"),
];

/**
 * Integrations realtime adapter (UC-INT-K04). A frame on the per-user stream
 * says only that the integrations of a workspace changed: the adapter marks
 * that workspace's reads stale and the open page refetches over REST. The key
 * is built from the frame, so a frame of another workspace never touches the
 * open one.
 */
export const integrationsRealtimeAdapter: ModuleRealtimeAdapter = {
  id: "integrations-adapter",
  supports: (envelope) => envelope.eventType === INTEGRATIONS_CHANGED_EVENT,
  validateAndHandle: async (envelope, context) =>
    context.invalidateQueries([integrationsRoot(envelope.workspaceId)]),
};
