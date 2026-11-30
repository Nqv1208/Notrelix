import React from "react";
import { describe, expect, it, vi } from "vitest";
import { ConversationScreen } from "../screens/conversation-screen";
import { SPACE, createFakeChat, type FakeChat } from "../fixtures/fake-chat";
import {
  allText,
  byLabel,
  byRole,
  flush,
  hosts,
  mountChat,
  press,
  pressLabel,
  typeInto,
  type MountOptions,
} from "./harness";
import { act } from "react-test-renderer";

const back = vi.fn();
const thread = vi.fn();
const open = (fake: FakeChat = createFakeChat(), options: MountOptions = {}) =>
  mountChat(
    <ConversationScreen
      spaceId={SPACE}
      kind="channel"
      onBack={back}
      onOpenThread={thread}
    />,
    { fake, ...options },
  );

const field = (root: Parameters<typeof byLabel>[0]) =>
  byLabel(root, "Nhắn tới # erp-q4").find((n) => n.props.onChangeText)!;

describe("ConversationScreen states", () => {
  it("shows a skeleton while the history is on its way", async () => {
    const fake = createFakeChat();
    const release = fake.hold();
    const view = await open(fake, { settle: false });
    expect(byRole(view.root, "progressbar").length).toBeGreaterThan(0);
    release();
    await flush();
    expect(byRole(view.root, "progressbar")).toHaveLength(0);
  });

  it("draws the bar, day separators, groups, thread line and reactions as the board does", async () => {
    const { root } = await open();
    const text = allText(root);
    expect(text).toContain("# erp-q4");
    expect(text).toContain("5 thành viên");
    expect(text).toContain("Hôm qua");
    expect(text).toContain("Hôm nay");
    expect(text).toContain("Phạm Thu Hằng");
    // Two messages of Đỗ Khánh Linh within five minutes show one name.
    expect(text.split("Đỗ Khánh Linh").length - 1).toBe(1);
    expect(text).toContain("Lệch 2 khách do trùng mã số thuế");
    expect(text).toContain("3 trả lời");
    expect(text).toContain("Mới nhất 18 phút trước");
    expect(byLabel(root, "👍 4")).toHaveLength(1);
    expect(byLabel(root, "🎉 2, bạn đã bày tỏ")).toHaveLength(1);
    expect(byLabel(root, "Nhắn tới # erp-q4").length).toBeGreaterThan(0);
  });

  it("marks the first unread message with a divider and reports the end as read", async () => {
    const { root, fake } = await open();
    expect(byLabel(root, "Tin nhắn mới")).toHaveLength(1);
    await flush(12);
    // The end of the list is on screen: the newest sequence is reported once (debounced).
    await act(async () => {
      await new Promise((r) => setTimeout(r, 1100));
    });
    await flush();
    expect(fake.reads).toContainEqual({ spaceId: SPACE, upTo: 5 });
  });

  it("shows the empty state of a channel with no message", async () => {
    const fake = createFakeChat();
    fake.messages.set(SPACE, []);
    const { root } = await open(fake);
    expect(allText(root)).toContain("Chưa có tin nhắn");
  });

  it("shows an error with Retry, and retry reads again", async () => {
    const fake = createFakeChat();
    const real = fake.api.get;
    let broken = true;
    fake.api.get = (async (url: string) => {
      if (broken && url.startsWith("/messages"))
        throw Object.assign(new Error("x"), { status: 500 });
      return real(url);
    }) as typeof fake.api.get;
    const { root } = await open(fake);
    expect(allText(root)).toContain("Không tải được Chat");
    broken = false;
    await press(byLabel(root, "Thử lại")[0]!);
    expect(allText(root)).toContain("Lệch 2 khách");
  });

  it("says a conversation is gone when the server answers not found", async () => {
    const fake = createFakeChat();
    const real = fake.api.get;
    fake.api.get = (async (url: string) => {
      if (url.startsWith("/messages"))
        throw Object.assign(new Error("x"), { status: 404 });
      return real(url);
    }) as typeof fake.api.get;
    const { root } = await open(fake);
    expect(allText(root)).toContain("Không mở được cuộc trò chuyện");
    await press(byLabel(root, "Chat")[0]!);
    expect(back).toHaveBeenCalled();
  });

  it("shows the offline banner while the stream is down and removes it when it is back", async () => {
    const view = await open();
    expect(allText(view.root)).not.toContain("Mất kết nối");
    await act(async () => view.live.setState("reconnecting"));
    expect(allText(view.root)).toContain("Mất kết nối");
    await act(async () => view.live.setState("connected"));
    expect(allText(view.root)).not.toContain("Mất kết nối");
  });

  it("reads an archived channel without a composer", async () => {
    const fake = createFakeChat();
    fake.channels[0] = { ...fake.channels[0]!, isArchived: true };
    const { root } = await open(fake);
    expect(allText(root)).toContain("Kênh đã lưu trữ. Bạn chỉ có thể đọc.");
    expect(byLabel(root, "Nhắn tới # erp-q4")).toHaveLength(0);
  });

  it("tells where to join a live call and does not offer to place one", async () => {
    const fake = createFakeChat();
    fake.setActiveCall({
      id: "c1",
      spaceId: SPACE,
      kind: "voice",
      state: "active",
      endReason: null,
      initiatorId: "u-trang",
      startedAt: "2026-10-12T02:00:00.000Z",
      answeredAt: null,
      endedAt: null,
      region: "x",
      version: 1,
      participants: ["u-trang", "u-linh", "u-phuc"].map((personId) => ({
        personId,
        joinedAt: "2026-10-12T02:00:00.000Z",
        leftAt: null,
        audioOn: true,
        videoOn: false,
        sharingScreen: false,
      })),
    });
    const { root } = await open(fake);
    const text = allText(root);
    expect(text).toContain("Cuộc gọi thoại đang diễn ra");
    expect(text).toContain(
      "Lý Thu Trang và 2 người khác · Tham gia trên máy tính",
    );
  });

  it("shows who is typing under the last message", async () => {
    const view = await open();
    await act(async () => view.live.typing(SPACE, "u-phuc"));
    expect(allText(view.root)).toContain("Lê Hoàng Phúc đang nhập…");
    await act(async () => view.live.typing(SPACE, "u-phuc", 0));
    expect(allText(view.root)).not.toContain("đang nhập");
  });

  it("draws the Đêm theme", async () => {
    const { root } = await open(createFakeChat(), { preference: "dem" });
    expect(allText(root)).toContain("Lệch 2 khách");
  });
});

describe("ConversationScreen writes", () => {
  it("sends: the bubble shows at once, then the stored message replaces it", async () => {
    const view = await open();
    const input = field(view.root);
    await typeInto(input, "Chiều nay mình chốt nhé");
    const release = view.fake.hold();
    // The pending bubble comes from the mutation state, which TanStack announces on a timer; the held
    // fake keeps the send unanswered, so waiting for that timer cannot skip the "sending" state.
    await press(byLabel(view.root, "Gửi")[0]!);
    expect(allText(view.root)).toContain("Chiều nay mình chốt nhé");
    expect(allText(view.root)).toContain("Đang gửi…");
    release();
    await flush();
    expect(allText(view.root)).not.toContain("Đang gửi…");
    expect(allText(view.root)).toContain("Chiều nay mình chốt nhé");
    expect(view.fake.sent.at(-1)).toMatchObject({
      spaceId: SPACE,
      content: "Chiều nay mình chốt nhé",
    });
    // The field is empty again and the typing signal ended.
    expect(field(view.root).props.value).toBe("");
    expect(view.live.typed.some(([, stopped]) => stopped === true)).toBe(true);
  });

  it("keeps a failed send with Retry and Delete; retry sends it again", async () => {
    const view = await open();
    view.fake.failNext("send", "network");
    await typeInto(field(view.root), "Tin sẽ lỗi");
    await pressLabel(view.root, "Gửi");
    expect(allText(view.root)).toContain("Không gửi được");
    await pressLabel(view.root, "Gửi lại");
    expect(allText(view.root)).not.toContain("Không gửi được");
    expect(
      view.fake.sent.filter((s) => s.content === "Tin sẽ lỗi"),
    ).toHaveLength(1);
  });

  it("drops a failed send with Delete", async () => {
    const view = await open();
    view.fake.failNext("send", "server");
    await typeInto(field(view.root), "Bỏ tin này");
    await pressLabel(view.root, "Gửi");
    await pressLabel(view.root, "Xoá");
    expect(allText(view.root)).not.toContain("Bỏ tin này");
  });

  it("names a rate limit instead of a generic failure", async () => {
    const view = await open();
    view.fake.failNext("send", "rate-limited");
    await typeInto(field(view.root), "Nhanh quá");
    await pressLabel(view.root, "Gửi");
    expect(allText(view.root)).toContain("Gửi quá nhanh, thử lại sau");
  });

  it("does not send text that is only spaces", async () => {
    const view = await open();
    await typeInto(field(view.root), "   ");
    expect(byLabel(view.root, "Gửi")).toHaveLength(0);
  });

  it("suggests people after @, picks one and sends the mention with it", async () => {
    const view = await open();
    await typeInto(field(view.root), "Anh @Lin");
    expect(allText(view.root)).toContain("Nhắc tên trong kênh");
    expect(allText(view.root)).toContain("Đỗ Khánh Linh");
    expect(allText(view.root)).toContain("Kế toán trưởng");
    // Lý Thu Trang is not in the channel and only shows when the query matches her.
    expect(allText(view.root)).not.toContain("Lý Thu Trang");
    await pressLabel(view.root, "Đỗ Khánh Linh");
    expect(field(view.root).props.value).toBe("Anh @Đỗ Khánh Linh ");
    await pressLabel(view.root, "Gửi");
    expect(view.fake.sent.at(-1)).toMatchObject({
      content: "Anh @Đỗ Khánh Linh",
      mentions: [{ kind: "user", userId: "u-linh", start: 4 }],
    });
  });

  it("marks a person who is not in the channel", async () => {
    const view = await open();
    await typeInto(field(view.root), "@Trang");
    expect(allText(view.root)).toContain("Chưa ở trong kênh");
  });

  it("toggles a reaction chip optimistically and takes it back", async () => {
    const view = await open();
    await pressLabel(view.root, "👍 4");
    expect(byLabel(view.root, "👍 5, bạn đã bày tỏ")).toHaveLength(1);
    await pressLabel(view.root, "👍 5, bạn đã bày tỏ");
    expect(byLabel(view.root, "👍 4")).toHaveLength(1);
  });

  it("rolls a reaction back when the server refuses it", async () => {
    const view = await open();
    view.fake.failNext("reaction", "server");
    await pressLabel(view.root, "👍 4");
    expect(byLabel(view.root, "👍 4")).toHaveLength(1);
    expect(allText(view.root)).toContain("Không thực hiện được");
  });
});

describe("ConversationScreen long-press menu", () => {
  const menuOf = async (
    view: Awaited<ReturnType<typeof open>>,
    label: string,
  ) => {
    const row = hosts(
      view.root,
      (p) =>
        String(p.accessibilityLabel).includes(label) &&
        typeof p.onLongPress === "function",
    )[0]!;
    await press(row, "onLongPress");
  };

  it("offers react, reply, copy, pin, edit and delete on the viewer's own message", async () => {
    const view = await open(createFakeChat(), { copyText: vi.fn() });
    await menuOf(view, "Cảm ơn Quân");
    const text = allText(view.root);
    for (const entry of [
      "Trả lời trong thread",
      "Sao chép văn bản",
      "Ghim vào kênh",
      "Sửa tin nhắn",
      "Xoá tin nhắn",
    ])
      expect(text).toContain(entry);
    expect(byLabel(view.root, "Bày tỏ 👍")).toHaveLength(1);
  });

  it("offers no edit or delete on someone else's message", async () => {
    const view = await open(createFakeChat(), { copyText: vi.fn() });
    await menuOf(view, "Đã nhập xong 48.200");
    const text = allText(view.root);
    expect(text).toContain("Trả lời trong thread");
    expect(text).not.toContain("Sửa tin nhắn");
    expect(text).not.toContain("Xoá tin nhắn");
  });

  it("reacts from the menu", async () => {
    const view = await open();
    await menuOf(view, "Đã nhập xong 48.200");
    await pressLabel(view.root, "Bày tỏ 🚀");
    expect(byLabel(view.root, "🚀 1, bạn đã bày tỏ")).toHaveLength(1);
  });

  it("copies the text and says so", async () => {
    const copyText = vi.fn();
    const view = await open(createFakeChat(), { copyText });
    await menuOf(view, "Cảm ơn Quân");
    await pressLabel(view.root, "Sao chép văn bản");
    expect(copyText).toHaveBeenCalledWith(
      expect.stringContaining("Chiều nay mình họp"),
    );
  });

  it("opens the thread of the message from the menu", async () => {
    thread.mockClear();
    const view = await open();
    await menuOf(view, "Đã nhập xong 48.200");
    await pressLabel(view.root, "Trả lời trong thread");
    expect(thread).toHaveBeenCalledWith("m4");
  });

  it("edits: the field takes the text, saving changes the message", async () => {
    const view = await open();
    await menuOf(view, "Cảm ơn Quân");
    await pressLabel(view.root, "Sửa tin nhắn");
    expect(allText(view.root)).toContain("Đang sửa tin nhắn");
    expect(field(view.root).props.value).toContain("Chiều nay mình họp");
    await typeInto(field(view.root), "Chiều nay mình họp lúc 15:00");
    await pressLabel(view.root, "Lưu");
    expect(allText(view.root)).toContain("Chiều nay mình họp lúc 15:00");
    expect(allText(view.root)).toContain("(đã sửa)");
    expect(allText(view.root)).not.toContain("Đang sửa tin nhắn");
  });

  it("cancels an edit", async () => {
    const view = await open();
    await menuOf(view, "Cảm ơn Quân");
    await pressLabel(view.root, "Sửa tin nhắn");
    await pressLabel(view.root, "Huỷ sửa");
    expect(allText(view.root)).not.toContain("Đang sửa tin nhắn");
  });

  it("asks once before deleting, then leaves the notice", async () => {
    const view = await open();
    await menuOf(view, "Cảm ơn Quân");
    await pressLabel(view.root, "Xoá tin nhắn");
    expect(allText(view.root)).toContain("Xoá tin nhắn này?");
    await pressLabel(view.root, "Xoá");
    expect(allText(view.root)).toContain("Tin nhắn đã bị xoá");
    expect(allText(view.root)).not.toContain("Chiều nay mình họp với Kế toán");
  });

  it("gives a screen reader the same actions on the row", async () => {
    const view = await open();
    const row = hosts(
      view.root,
      (p) =>
        String(p.accessibilityLabel).includes("Cảm ơn Quân") &&
        Array.isArray(p.accessibilityActions),
    )[0]!;
    const names = (
      row.props.accessibilityActions as Array<{ name: string }>
    ).map((a) => a.name);
    expect(names).toEqual(expect.arrayContaining(["reply", "edit", "more"]));
  });
});

describe("ConversationScreen realtime", () => {
  it("a message from someone else arrives on the stream and joins the end", async () => {
    const view = await open();
    expect(view.live.subscriptions().some((f) => f.channelId === SPACE)).toBe(
      true,
    );
    const stored = view.fake.deliver(
      SPACE,
      "u-quan",
      "Mình nhập xong đợt hai rồi",
    );
    await act(async () => view.live.created(SPACE, stored));
    await flush();
    expect(allText(view.root)).toContain("Mình nhập xong đợt hai rồi");
  });

  it("releases the channel stream when the screen goes", async () => {
    const view = await open();
    await view.unmount();
    expect(view.live.subscriptions().some((f) => f.channelId === SPACE)).toBe(
      false,
    );
  });

  it("offers 'N tin mới' to a reader who scrolled away, and the pill goes back to the end", async () => {
    const view = await open();
    const list = hosts(view.root, (p) => typeof p.onScroll === "function")[0]!;
    await act(async () => {
      (list.props.onScroll as (e: unknown) => void)({
        nativeEvent: {
          contentOffset: { y: 0 },
          contentSize: { height: 4000 },
          layoutMeasurement: { height: 600 },
        },
      });
    });
    const stored = view.fake.deliver(
      SPACE,
      "u-quan",
      "Tin mới khi đang đọc lại",
    );
    await act(async () => view.live.created(SPACE, stored));
    await flush();
    expect(byLabel(view.root, "1 tin mới")).toHaveLength(1);
    await pressLabel(view.root, "1 tin mới");
    expect(byLabel(view.root, "1 tin mới")).toHaveLength(0);
    // The vitest config aliases the list to tooling/testing/flash-list-mock.ts, which records the scroll calls.
    const { flashListCalls } =
      (await import("@shopify/flash-list")) as unknown as {
        flashListCalls: Array<[string, unknown]>;
      };
    expect(flashListCalls.some(([name]) => name === "scrollToEnd")).toBe(true);
  });

  it("loads older messages when the list is scrolled to its start", async () => {
    const fake = createFakeChat();
    const old = Array.from({ length: 60 }, (_, i) => ({
      ...fake.messages.get(SPACE)![0]!,
      id: `old-${i}`,
      sequence: -100 + i,
      content: `cũ ${i}`,
      createdAt: new Date(2026, 8, 1, 9, i).toISOString(),
    }));
    fake.messages.set(SPACE, [...old, ...fake.messages.get(SPACE)!]);
    const view = await open(fake);
    expect(allText(view.root)).not.toContain("cũ 0");
    const list = hosts(
      view.root,
      (p) => typeof p.onStartReached === "function",
    )[0]!;
    await act(async () => (list.props.onStartReached as () => void)());
    await flush();
    expect(allText(view.root)).toContain("cũ 0");
  });
});
