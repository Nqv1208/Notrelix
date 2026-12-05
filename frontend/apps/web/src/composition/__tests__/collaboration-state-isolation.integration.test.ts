import { describe, expect, it, vi } from "vitest";
import { createQueryClient } from "@notrelix/query";
import { createSessionEventBus } from "@notrelix/runtime-web";
import { docsQueryKeys } from "@notrelix/docs-state";
import { collaborationQueryKeys } from "@notrelix/features-collaboration";
import { notificationsQueryKeys } from "@notrelix/features-notifications";
import {
  inboxQueryKey,
  inboxSummaryQueryKey,
} from "@notrelix/features-workspace/query/keys";
import { wmQueryKeys } from "@notrelix/work-management-state";
import { createApplicationLifecycle } from "../application-lifecycle";

/**
 * Collaboration state across a workspace or account switch (UC-COL-G15): every
 * comment list, unread boundary, Inbox list and badge, and the person's
 * notification choices live in the one QueryClient under keys that carry the
 * workspace or the account, and the lifecycle drops all of them on a switch.
 */
function createHarness() {
  const queryClient = createQueryClient();
  const lifecycle = createApplicationLifecycle({
    queryClient,
    realtime: {
      connect: vi.fn(async () => undefined),
      disconnect: vi.fn(),
      subscribe: vi.fn(() => () => undefined),
      subscribeState: vi.fn(() => () => undefined),
      subscribeRecovery: vi.fn(() => () => undefined),
      subscribeEphemeral: vi.fn(() => () => undefined),
      subscribePagePresence: vi.fn(() => () => undefined),
      sendTyping: vi.fn(),
      sendPresence: vi.fn(),
      getState: vi.fn(() => "connected" as const),
      dispose: vi.fn(),
    },
    sessionEvents: createSessionEventBus(),
    navigateToSignedOut: vi.fn(),
  });
  return { queryClient, lifecycle };
}

function seed(
  queryClient: ReturnType<typeof createQueryClient>,
  workspaceId: string,
  accountId: string,
) {
  queryClient.setQueryData(
    collaborationQueryKeys.comments(workspaceId, "target-1"),
    [{ id: `${workspaceId}-c1` }],
  );
  queryClient.setQueryData(wmQueryKeys.cardUpdates(workspaceId, "card-1"), [
    { id: `${workspaceId}-card-c1` },
  ]);
  queryClient.setQueryData(docsQueryKeys.comments(workspaceId, "page-1"), [
    { id: `${workspaceId}-page-c1` },
  ]);
  queryClient.setQueryData(
    docsQueryKeys.commentReadState(workspaceId, "page-1"),
    { unread: 3 },
  );
  queryClient.setQueryData(inboxQueryKey(workspaceId), {
    items: [{ id: `${workspaceId}-n1` }],
  });
  queryClient.setQueryData(inboxSummaryQueryKey(accountId), { total: 4 });
  queryClient.setQueryData(notificationsQueryKeys.preferences(accountId), {
    version: 2,
  });
}

describe("collaboration state across a switch (UC-COL-G15)", () => {
  it("keeps the same target's lists in separate entries per workspace and per account", () => {
    const { queryClient } = createHarness();
    seed(queryClient, "ws-a", "acc-a");
    seed(queryClient, "ws-b", "acc-b");

    for (const read of [
      (ws: string) => collaborationQueryKeys.comments(ws, "target-1"),
      (ws: string) => wmQueryKeys.cardUpdates(ws, "card-1"),
      (ws: string) => docsQueryKeys.comments(ws, "page-1"),
      (ws: string) => inboxQueryKey(ws),
    ]) {
      expect(queryClient.getQueryData(read("ws-a"))).not.toEqual(
        queryClient.getQueryData(read("ws-b")),
      );
    }
    expect(
      queryClient.getQueryData(inboxSummaryQueryKey("acc-a")),
    ).toBeDefined();
    expect(
      queryClient.getQueryData(notificationsQueryKeys.preferences("acc-c")),
    ).toBeUndefined();
  });

  it("a workspace switch leaves no comment, boundary, Inbox or preference entry of the old workspace", () => {
    const { queryClient, lifecycle } = createHarness();
    lifecycle.prepareWorkspaceTransition("ws-a");
    seed(queryClient, "ws-a", "acc-a");

    lifecycle.prepareWorkspaceTransition("ws-b");

    expect(queryClient.getQueryCache().getAll()).toHaveLength(0);
    lifecycle.dispose();
  });

  it("an account switch leaves nothing of the previous person, and a slow comment read of the old workspace never lands", async () => {
    const { queryClient, lifecycle } = createHarness();
    lifecycle.prepareAccountTransition("acc-a");
    lifecycle.prepareWorkspaceTransition("ws-a");
    seed(queryClient, "ws-a", "acc-a");

    let release: (value: unknown) => void = () => undefined;
    const slow = queryClient.fetchQuery({
      queryKey: collaborationQueryKeys.comments("ws-a", "target-2"),
      queryFn: () =>
        new Promise((resolve) => {
          release = resolve;
        }),
    });
    lifecycle.prepareAccountTransition("acc-b");
    release([{ id: "late" }]);
    await slow.catch(() => undefined);

    expect(queryClient.getQueryCache().getAll()).toHaveLength(0);
    lifecycle.dispose();
  });
});
