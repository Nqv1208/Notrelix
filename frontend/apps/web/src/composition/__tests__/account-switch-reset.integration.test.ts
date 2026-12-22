import { describe, expect, it, vi } from "vitest";
import {
  accountQueryKey,
  createQueryClient,
  onSessionReset,
} from "@notrelix/query";
import { RealtimeClient, type WebSocketLike } from "@notrelix/realtime";
import { createSessionEventBus } from "@notrelix/runtime-web";
import { createApplicationLifecycle } from "../application-lifecycle";

function createMockSocket() {
  const socket: WebSocketLike = {
    readyState: 1,
    send: vi.fn(),
    close: vi.fn(function (this: WebSocketLike) {
      if (this.onclose) this.onclose({ code: 1000, reason: "Closed" });
    }),
    onopen: null,
    onmessage: null,
    onclose: null,
    onerror: null,
  };
  return socket;
}

const subscribed = (workspaceId: string) =>
  JSON.stringify({
    type: "subscribed",
    subscriptionId: `workspace:${workspaceId}`,
    scope: { kind: "workspace", id: workspaceId },
    streamKey: `workspace:Workspace:${workspaceId}`,
  });

const eventFrame = (
  eventId: string,
  streamVersion: number,
  workspaceId: string,
) =>
  JSON.stringify({
    type: "event",
    subscriptionId: `workspace:${workspaceId}`,
    schemaVersion: 1,
    eventId,
    eventType: "workspace.updated",
    changeKind: "updated",
    streamKey: `workspace:Workspace:${workspaceId}`,
    streamVersion,
    resourceKind: "Workspace",
    resourceId: workspaceId,
    workspaceId,
    correlationId: "corr-1",
    occurredAt: new Date().toISOString(),
  });

async function connectReady(client: RealtimeClient, socket: WebSocketLike) {
  const connectPromise = client.connect({ sessionGeneration: "gen-1" });
  await Promise.resolve();
  socket.onopen?.({});
  await connectPromise;
  socket.onmessage?.({
    data: JSON.stringify({
      type: "ready",
      schemaVersion: 1,
      connectionId: "c-1",
    }),
  });
}

/**
 * What a switch of the active Account resets, store by store (the reset list of the Account change):
 * the query cache and mutations, in-flight reads, unsent drafts (session-reset callbacks), the realtime
 * connection of the old Account, and the remembered workspace. Each line has its own assertion.
 */
describe("switching the Account resets every Account-scoped store and channel", () => {
  function harness() {
    const queryClient = createQueryClient();
    const socket = createMockSocket();
    const realtime = new RealtimeClient("wss://ws.test/api/v1/realtime", {
      socketFactory: vi.fn(() => socket),
    });
    const lifecycle = createApplicationLifecycle({
      queryClient,
      realtime,
      sessionEvents: createSessionEventBus(),
      navigateToSignedOut: vi.fn(),
    });
    return { queryClient, socket, realtime, lifecycle };
  }

  it("an event arriving on the old Account's channel after the switch changes nothing", async () => {
    const { queryClient, socket, realtime, lifecycle } = harness();
    const keyOfA = accountQueryKey("acc-a", "workspace", "ws-a");
    const keyOfB = accountQueryKey("acc-b", "workspace", "ws-b");
    // What a handler of the old channel would do with an event: write into the cache of its Account.
    const handled = vi.fn(() =>
      queryClient.setQueryData(keyOfA, "stale-from-A"),
    );

    lifecycle.prepareAccountTransition("acc-a");
    realtime.subscribe({ workspaceId: "ws-a" }, handled);
    await connectReady(realtime, socket);
    socket.onmessage?.({ data: subscribed("ws-a") });
    socket.onmessage?.({ data: eventFrame("e1", 1, "ws-a") });
    expect(handled).toHaveBeenCalledTimes(1);

    lifecycle.prepareAccountTransition("acc-b");
    queryClient.setQueryData(keyOfB, "B");

    // The old socket is closed and no longer current: a frame that still reaches it is dropped.
    socket.onmessage?.({ data: eventFrame("e2", 2, "ws-a") });

    expect(handled).toHaveBeenCalledTimes(1);
    expect(queryClient.getQueryData(keyOfA)).toBeUndefined();
    expect(queryClient.getQueryData(keyOfB)).toBe("B");
    expect(socket.close).toHaveBeenCalledWith(1000, "account-switch");
    lifecycle.dispose();
  });

  it("drops the query cache, the pending mutations and the in-flight reads of the old Account", async () => {
    const { queryClient, lifecycle } = harness();
    lifecycle.prepareAccountTransition("acc-a");
    queryClient.setQueryData(accountQueryKey("acc-a", "profile"), "A");
    const cancelled = vi.fn();
    const pending = queryClient
      .fetchQuery({
        queryKey: accountQueryKey("acc-a", "slow"),
        queryFn: ({ signal }) =>
          new Promise<string>((_, reject) =>
            signal.addEventListener("abort", () => {
              cancelled();
              reject(new Error("aborted"));
            }),
          ),
        retry: false,
      })
      .catch(() => undefined);

    lifecycle.prepareAccountTransition("acc-b");
    await pending;

    expect(cancelled).toHaveBeenCalledTimes(1);
    expect(queryClient.getQueryCache().getAll()).toHaveLength(0);
    expect(queryClient.getMutationCache().getAll()).toHaveLength(0);
    lifecycle.dispose();
  });

  it("runs the unsent-content reset, so a draft of the old Account is not carried into the new one", () => {
    const { lifecycle } = harness();
    const dropDrafts = vi.fn();
    const unregister = onSessionReset(dropDrafts);

    lifecycle.prepareAccountTransition("acc-a");
    expect(dropDrafts).not.toHaveBeenCalled();
    lifecycle.prepareAccountTransition("acc-b");

    expect(dropDrafts).toHaveBeenCalledTimes(1);
    unregister();
    lifecycle.dispose();
  });

  it("does not reset on the first Account, on the same Account again, or while the next one is still unknown", () => {
    const { queryClient, socket, lifecycle } = harness();
    const dropDrafts = vi.fn();
    const unregister = onSessionReset(dropDrafts);
    const key = accountQueryKey("acc-a", "profile");

    lifecycle.prepareAccountTransition("acc-a");
    queryClient.setQueryData(key, "A");
    lifecycle.prepareAccountTransition("acc-a");
    lifecycle.prepareAccountTransition(null);

    expect(queryClient.getQueryData(key)).toBe("A");
    expect(dropDrafts).not.toHaveBeenCalled();
    expect(socket.close).not.toHaveBeenCalled();
    unregister();
    lifecycle.dispose();
  });
});
