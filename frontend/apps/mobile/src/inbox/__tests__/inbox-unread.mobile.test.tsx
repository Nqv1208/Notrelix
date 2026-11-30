import React from "react";
import { act } from "react-test-renderer";
import { describe, expect, it } from "vitest";
import { Text } from "react-native";
import { useInboxRealtime, useInboxUnread } from "../data/inbox-queries";
import { createFakeInbox } from "../fixtures/fake-inbox";
import { allText, flush, mountInbox } from "./harness";

/** What the tab layout draws: the "Hộp thư" badge and the workspace-tile dot. */
function TabBadge() {
  useInboxRealtime();
  const { current, others } = useInboxUnread();
  return <Text>{`badge ${current} other ${others}`}</Text>;
}

describe("Inbox unread numbers", () => {
  it("reads the unread count of the open workspace and of the others", async () => {
    const fake = createFakeInbox();
    fake.otherUnread = 3;
    const { root } = await mountInbox(<TabBadge />, fake);
    expect(allText(root)).toBe("badge 3 other 3");
  });

  it("refreshes the badge when the person's stream says the Inbox changed", async () => {
    const fake = createFakeInbox();
    const { root } = await mountInbox(<TabBadge />, fake);
    expect(fake.realtime.subscriptions).toBe(1);
    fake.entries[3]!.unread = true;
    fake.otherUnread = 2;
    await act(async () => {
      fake.realtime.emit({ eventType: "inbox.changed", workspaceId: "ws-2" });
    });
    await flush();
    expect(allText(root)).toBe("badge 4 other 2");
  });

  it("ignores frames of other kinds", async () => {
    const fake = createFakeInbox();
    const { root } = await mountInbox(<TabBadge />, fake);
    fake.entries[3]!.unread = true;
    await act(async () => {
      fake.realtime.emit({
        eventType: "work.item.updated",
        workspaceId: "ws-1",
      });
    });
    await flush();
    expect(allText(root)).toBe("badge 3 other 0");
  });

  it("stops listening when the tab layout unmounts", async () => {
    const fake = createFakeInbox();
    const view = await mountInbox(<TabBadge />, fake);
    expect(fake.realtime.subscriptions).toBe(1);
    await view.unmount();
    expect(fake.realtime.subscriptions).toBe(0);
  });
});
