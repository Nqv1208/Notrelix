import React from "react";
import { describe, expect, it, vi } from "vitest";
import { act, create } from "react-test-renderer";
import { Text } from "react-native";
import { chatQueryKeys } from "@notrelix/features-chat/query/keys";
import { useChatHost } from "../host/chat-host";
import { useUnreadConversations } from "../data/use-chat-list";
import { ConversationScreen } from "../screens/conversation-screen";
import { SPACE } from "../fixtures/fake-chat";
import {
  allText,
  byLabel,
  flush,
  mountChat,
  press,
  pressLabel,
  typeInto,
} from "./harness";

function Badge() {
  return <Text>{`badge:${useUnreadConversations()}`}</Text>;
}

describe("ChatHostProvider", () => {
  it("holds the workspace and per-person streams while it is mounted and drops them after", async () => {
    const view = await mountChat(<Badge />);
    const filters = view.live.subscriptions();
    expect(filters).toContainEqual({ workspaceId: "ws-1" });
    expect(filters).toContainEqual({ workspaceId: "ws-1", userId: "u-ha" });
    await view.unmount();
    expect(view.live.subscriptions()).toHaveLength(0);
  });

  it("works without a realtime client: the screens read over REST only", async () => {
    const view = await mountChat(<Badge />, { realtime: false });
    expect(allText(view.root)).toBe("badge:2");
  });

  it("feeds the Chat tab badge with the conversations that have unread messages", async () => {
    const view = await mountChat(<Badge />);
    expect(allText(view.root)).toBe("badge:2");
  });

  it("lowers the badge when an unread frame says a conversation was read elsewhere", async () => {
    const view = await mountChat(<Badge />);
    await act(async () => {
      view.live.emitUser({
        eventType: "chat.unread.changed",
        eventId: "e1",
        resourceId: "u-ha",
        workspaceId: "ws-1",
        timestamp: "2026-10-12T03:00:00.000Z",
        payload: { spaceId: "dm-trang", unread: 0, mentions: 0 },
      });
    });
    await flush();
    expect(allText(view.root)).toBe("badge:1");
  });

  it("marks the open space as being viewed and clears it on leaving", async () => {
    const view = await mountChat(
      <ConversationScreen
        spaceId={SPACE}
        kind="channel"
        onBack={() => {}}
        onOpenThread={() => {}}
      />,
    );
    expect(view.queryClient.getQueryData(chatQueryKeys.viewing("ws-1"))).toBe(
      SPACE,
    );
    await view.unmount();
    expect(
      view.queryClient.getQueryData(chatQueryKeys.viewing("ws-1")),
    ).toBeNull();
  });

  it("refuses to be used without the provider", async () => {
    class Catch extends React.Component<
      { children: React.ReactNode },
      { message: string | null }
    > {
      state = { message: null as string | null };
      static getDerivedStateFromError(error: Error) {
        return { message: error.message };
      }
      render() {
        return this.state.message ? (
          <Text>{this.state.message}</Text>
        ) : (
          this.props.children
        );
      }
    }
    const Probe = () => {
      useChatHost();
      return null;
    };
    const spy = vi.spyOn(console, "error").mockImplementation(() => {});
    let renderer!: ReturnType<typeof create>;
    await act(async () => {
      renderer = create(
        <Catch>
          <Probe />
        </Catch>,
      );
    });
    expect(allText(renderer.root)).toBe("useChatHost needs a ChatHostProvider");
    spy.mockRestore();
  });
});

describe("attach", () => {
  const open = (pick?: () => Promise<readonly File[]>) =>
    mountChat(
      <ConversationScreen
        spaceId={SPACE}
        kind="channel"
        onBack={() => {}}
        onOpenThread={() => {}}
      />,
      { pickFiles: pick },
    );

  it("has no attach button when the host cannot pick files", async () => {
    const view = await open();
    expect(byLabel(view.root, "Đính kèm tệp")).toHaveLength(0);
  });

  it("shows the picked file as a chip, removes it, and sends text with the rest", async () => {
    const file = new File(["x"], "bao-cao.pdf", { type: "application/pdf" });
    const view = await open(async () => [file]);
    await pressLabel(view.root, "Đính kèm tệp");
    expect(allText(view.root)).toContain("bao-cao.pdf");
    expect(allText(view.root)).toContain(
      "Hãy nhập tin nhắn để gửi kèm các tệp này.",
    );
    expect(byLabel(view.root, "Gửi")).toHaveLength(0);
    await pressLabel(view.root, "Bỏ tệp bao-cao.pdf");
    expect(allText(view.root)).not.toContain("bao-cao.pdf");
    await pressLabel(view.root, "Đính kèm tệp");
    const input = byLabel(view.root, "Nhắn tới # erp-q4").find(
      (n) => n.props.onChangeText,
    )!;
    await typeInto(input, "Gửi anh báo cáo");
    await press(byLabel(view.root, "Gửi")[0]!);
    expect(view.fake.sent.at(-1)).toMatchObject({ content: "Gửi anh báo cáo" });
    expect(allText(view.root)).not.toContain("bao-cao.pdf");
  });
});
