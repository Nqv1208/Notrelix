import { describe, expect, it, vi } from "vitest";
import { QueryClient, QueryObserver } from "@tanstack/react-query";
import { RealtimeClient, type WebSocketLike } from "@notrelix/realtime";
import { workspaceQueryKey } from "@notrelix/query";
import { handleWorkspaceRecovery } from "../../realtime/workspace-recovery-policy";
import { reportsKeys } from "../../routes/workspaces/$workspaceId/reports/use-reports";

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

function subscribed(workspaceId: string): string {
  return JSON.stringify({
    type: "subscribed",
    subscriptionId: `workspace:${workspaceId}`,
    scope: { kind: "workspace", id: workspaceId },
    streamKey: `workspace:Workspace:${workspaceId}`,
  });
}

function eventFrame(
  eventId: string,
  streamVersion: number,
  workspaceId = "ws-1",
): string {
  return JSON.stringify({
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
}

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

describe("integration: realtime recovery reaches the query cache", () => {
  it("a stream gap invalidates the canonical workspace-scoped keys and the next event continues", async () => {
    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });
    const wsKey = ["workspace", "ws-1", "workspace", "detail"];
    const otherWsKey = ["workspace", "ws-2", "workspace", "detail"];
    queryClient.setQueryData(wsKey, { name: "Old" });
    queryClient.setQueryData(otherWsKey, { name: "Other" });

    const socket = createMockSocket();
    const client = new RealtimeClient("wss://ws.test/api/v1/realtime", {
      socketFactory: vi.fn(() => socket),
    });
    const events = vi.fn();
    client.subscribe({ workspaceId: "ws-1" }, events);
    client.subscribeRecovery((signal) => {
      void handleWorkspaceRecovery({
        workspaceId: signal.workspaceId,
        accountId: "user-1",
        invalidateQueries: async (keys) => {
          await Promise.all(
            keys.map((queryKey) => queryClient.invalidateQueries({ queryKey })),
          );
        },
      });
    });

    await connectReady(client, socket);
    socket.onmessage?.({ data: subscribed("ws-1") });
    // Subscription ack re-establishes authoritative state.
    expect(queryClient.getQueryState(wsKey)?.isInvalidated).toBe(true);
    queryClient.setQueryData(wsKey, { name: "Fresh" });
    expect(queryClient.getQueryState(wsKey)?.isInvalidated).toBe(false);

    socket.onmessage?.({ data: eventFrame("e1", 1) });
    socket.onmessage?.({ data: eventFrame("e3", 3) }); // gap

    expect(queryClient.getQueryState(wsKey)?.isInvalidated).toBe(true);
    expect(queryClient.getQueryState(otherWsKey)?.isInvalidated).toBe(false);
    expect(events).toHaveBeenCalledTimes(1);

    // Recovery rebased the checkpoint: the next +1 event is consumed once.
    socket.onmessage?.({ data: eventFrame("e4", 4) });
    expect(events).toHaveBeenCalledTimes(2);
  });

  it("repeated gaps converge the open workspace screen to the latest server state", async () => {
    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });
    const wsKey = ["workspace", "ws-1", "workspace", "detail"];
    let server = "v0";
    const queryFn = vi.fn(async () => server);
    // An open screen observes the key, so every invalidation refetches it.
    const observer = new QueryObserver(queryClient, {
      queryKey: wsKey,
      queryFn,
      staleTime: Infinity,
    });
    const stop = observer.subscribe(() => undefined);
    await vi.waitFor(() => expect(queryClient.getQueryData(wsKey)).toBe("v0"));

    const socket = createMockSocket();
    const client = new RealtimeClient("wss://ws.test/api/v1/realtime", {
      socketFactory: vi.fn(() => socket),
    });
    client.subscribe({ workspaceId: "ws-1" }, vi.fn());
    client.subscribeRecovery((signal) => {
      void handleWorkspaceRecovery({
        workspaceId: signal.workspaceId,
        accountId: "user-1",
        invalidateQueries: async (keys) => {
          await Promise.all(
            keys.map((queryKey) => queryClient.invalidateQueries({ queryKey })),
          );
        },
      });
    });
    await connectReady(client, socket);
    socket.onmessage?.({ data: subscribed("ws-1") });
    await vi.waitFor(() => expect(queryFn).toHaveBeenCalledTimes(2));

    socket.onmessage?.({ data: eventFrame("e1", 1) });
    // Three gaps in a row while the server keeps changing: nothing is dropped, nothing loops.
    for (const [eventId, version, next] of [
      ["e3", 3, "v1"],
      ["e6", 6, "v2"],
      ["e9", 9, "v3"],
    ] as const) {
      server = next;
      socket.onmessage?.({ data: eventFrame(eventId, version) });
    }

    await vi.waitFor(() => expect(queryClient.getQueryData(wsKey)).toBe("v3"));
    const settledCalls = queryFn.mock.calls.length;
    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(queryFn).toHaveBeenCalledTimes(settledCalls);
    expect(settledCalls).toBeLessThanOrEqual(2 + 3);
    stop();
  });

  it("after a workspace switch a late event of the previous workspace does not touch the new one", async () => {
    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });
    const keyB = ["workspace", "ws-b", "workspace", "detail"];
    queryClient.setQueryData(keyB, { name: "B" });

    const socket = createMockSocket();
    const client = new RealtimeClient("wss://ws.test/api/v1/realtime", {
      socketFactory: vi.fn(() => socket),
    });
    const invalidateB = vi.fn(() =>
      queryClient.invalidateQueries({ queryKey: keyB }),
    );

    const offA = client.subscribe({ workspaceId: "ws-a" }, invalidateB);
    await connectReady(client, socket);
    socket.onmessage?.({ data: subscribed("ws-a") });

    offA();
    client.subscribe({ workspaceId: "ws-b" }, invalidateB);
    socket.onmessage?.({ data: subscribed("ws-b") });

    socket.onmessage?.({ data: eventFrame("late-a", 1, "ws-a") });

    expect(invalidateB).not.toHaveBeenCalled();
    expect(queryClient.getQueryState(keyB)?.isInvalidated).toBe(false);
  });

  it("after a gap the open run log of a rule shows the true state, and another workspace's log is not touched (UC-AUT-L02)", async () => {
    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });
    // The run log reads the runs of the open rule under the Automation prefix of the workspace.
    const runsKey = ["workspace", "ws-1", "automation", "runs", "rule-1"];
    const otherRunsKey = ["workspace", "ws-2", "automation", "runs", "rule-1"];
    queryClient.setQueryData(otherRunsKey, "Running");
    let server = "Running";
    const observer = new QueryObserver(queryClient, {
      queryKey: runsKey,
      queryFn: async () => server,
      staleTime: Infinity,
    });
    const stop = observer.subscribe(() => undefined);
    await vi.waitFor(() =>
      expect(queryClient.getQueryData(runsKey)).toBe("Running"),
    );

    const socket = createMockSocket();
    const client = new RealtimeClient("wss://ws.test/api/v1/realtime", {
      socketFactory: vi.fn(() => socket),
    });
    client.subscribe({ workspaceId: "ws-1" }, vi.fn());
    client.subscribeRecovery((signal) => {
      void handleWorkspaceRecovery({
        workspaceId: signal.workspaceId,
        accountId: "user-1",
        invalidateQueries: async (keys) => {
          await Promise.all(
            keys.map((queryKey) => queryClient.invalidateQueries({ queryKey })),
          );
        },
      });
    });
    await connectReady(client, socket);
    socket.onmessage?.({ data: subscribed("ws-1") });
    socket.onmessage?.({ data: eventFrame("e1", 1) });

    // The run finished while the connection was down: the frame that said so is lost (a gap).
    server = "Succeeded";
    socket.onmessage?.({ data: eventFrame("e5", 5) });

    await vi.waitFor(() =>
      expect(queryClient.getQueryData(runsKey)).toBe("Succeeded"),
    );
    expect(queryClient.getQueryState(otherRunsKey)?.isInvalidated).toBe(false);
    stop();
  });

  it("an open report is read again after a missed notice and after a reconnect (UC-ANA-X01)", async () => {
    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });
    let server = 1;
    // What an open reports screen observes: the list, one dashboard, its drill-down and the work report.
    const open = [
      reportsKeys.list("ws-1"),
      reportsKeys.report("ws-1", "r1", null),
      reportsKeys.drill("ws-1", "r1", "row"),
      workspaceQueryKey("ws-1", "work-report", "report", { weeks: 8 }),
    ];
    const stops = open.map((queryKey) =>
      new QueryObserver(queryClient, {
        queryKey,
        queryFn: async () => server,
        staleTime: Infinity,
      }).subscribe(() => undefined),
    );
    const figures = () => open.map((key) => queryClient.getQueryData(key));
    await vi.waitFor(() => expect(figures()).toEqual([1, 1, 1, 1]));

    const socket = createMockSocket();
    const client = new RealtimeClient("wss://ws.test/api/v1/realtime", {
      socketFactory: vi.fn(() => socket),
    });
    client.subscribe({ workspaceId: "ws-1" }, vi.fn());
    client.subscribeRecovery((signal) => {
      void handleWorkspaceRecovery({
        workspaceId: signal.workspaceId,
        accountId: "user-1",
        invalidateQueries: async (keys) => {
          await Promise.all(
            keys.map((queryKey) => queryClient.invalidateQueries({ queryKey })),
          );
        },
      });
    });
    await connectReady(client, socket);
    socket.onmessage?.({ data: subscribed("ws-1") });
    socket.onmessage?.({ data: eventFrame("e1", 1) });

    server = 2;
    socket.onmessage?.({ data: eventFrame("e3", 3) }); // e2 was missed
    await vi.waitFor(() => expect(figures()).toEqual([2, 2, 2, 2]));

    server = 3;
    socket.onmessage?.({ data: subscribed("ws-1") }); // the resubscription after a reconnect
    await vi.waitFor(() => expect(figures()).toEqual([3, 3, 3, 3]));
    stops.forEach((stop) => stop());
  });
});
