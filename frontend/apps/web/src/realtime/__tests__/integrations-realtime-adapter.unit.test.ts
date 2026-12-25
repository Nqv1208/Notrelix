import { describe, expect, it, vi } from "vitest";
import type { RealtimeEnvelope } from "@notrelix/realtime";
import { integrationsKeys } from "../../routes/workspaces/$workspaceId/integrations/use-integrations";
import {
  INTEGRATIONS_CHANGED_EVENT,
  integrationsRealtimeAdapter,
} from "../integrations-realtime-adapter";

const envelope = (over: Partial<RealtimeEnvelope> = {}): RealtimeEnvelope =>
  ({
    schemaVersion: 1,
    eventId: "evt-1",
    eventType: INTEGRATIONS_CHANGED_EVENT,
    changeKind: INTEGRATIONS_CHANGED_EVENT,
    subscriptionId: "user:me",
    streamKey: "user:notifications:me",
    streamVersion: 1,
    resourceKind: "notifications",
    resourceId: "me",
    aggregateId: "me",
    workspaceId: "ws-a",
    ...over,
  }) as RealtimeEnvelope;

describe("integrations realtime adapter (UC-INT-K04)", () => {
  it("takes only the integrations fact", () => {
    expect(integrationsRealtimeAdapter.supports(envelope())).toBe(true);
    expect(
      integrationsRealtimeAdapter.supports(
        envelope({ eventType: "inbox.changed" }),
      ),
    ).toBe(false);
  });

  it("marks the page's own query root stale, so list, detail and logs are read again", async () => {
    const invalidateQueries = vi.fn();
    await integrationsRealtimeAdapter.validateAndHandle(envelope(), {
      workspaceId: "ws-a",
      invalidateQueries,
    });
    expect(invalidateQueries).toHaveBeenCalledWith([
      [...integrationsKeys.all("ws-a")],
    ]);
  });

  it("never touches the open workspace for a late frame of the previous one", async () => {
    const invalidateQueries = vi.fn();
    await integrationsRealtimeAdapter.validateAndHandle(
      envelope({ workspaceId: "ws-a" }),
      { workspaceId: "ws-b", invalidateQueries },
    );
    expect(invalidateQueries).toHaveBeenCalledTimes(1);
    expect(JSON.stringify(invalidateQueries.mock.calls)).not.toContain("ws-b");
  });
});
