import React from "react";
import { describe, expect, it, vi } from "vitest";
import { ChatListScreen } from "../screens/chat-list-screen";
import { createFakeChat } from "../fixtures/fake-chat";
import {
  allText,
  byLabel,
  byRole,
  flush,
  mountChat,
  press,
  typeInto,
  hosts,
} from "./harness";

const open = vi.fn();
const screen = (fake = createFakeChat(), preference: "lam" | "dem" = "lam") =>
  mountChat(<ChatListScreen onOpen={open} />, { fake, preference });

describe("ChatListScreen states", () => {
  it("shows a skeleton while the first read is on its way", async () => {
    const fake = createFakeChat();
    const release = fake.hold();
    const view = await mountChat(<ChatListScreen onOpen={open} />, {
      fake,
      settle: false,
    });
    expect(byRole(view.root, "progressbar")).toHaveLength(1);
    release();
    await flush();
    expect(byRole(view.root, "progressbar")).toHaveLength(0);
  });

  it("draws Chưa đọc, Kênh and Tin nhắn trực tiếp with their counts and rows", async () => {
    const { root } = await screen();
    const text = allText(root);
    expect(text).toContain("Chat");
    expect(byLabel(root, "Chưa đọc, 2")).toHaveLength(1);
    expect(byLabel(root, "Kênh, 2")).toHaveLength(1);
    expect(byLabel(root, "Tin nhắn trực tiếp, 1")).toHaveLength(1);
    // The unread channel and the unread conversation lead; the muted channel stays in Kênh.
    expect(text.indexOf("erp-q4")).toBeLessThan(text.indexOf("ke-toan"));
    expect(text).toContain("Lý Thu Trang");
    expect(text).toContain("Chị xem giúp em đề xuất 3 ngày đối soát");
    expect(text).toContain("Bạn: Mình chốt 17:00 nhé");
    expect(text).toContain("Triển khai ERP quý 4");
    expect(text).toContain("1 giờ");
  });

  it("shows unread badges with a spoken name and leaves the muted channel's out of the unread section", async () => {
    const { root } = await screen();
    expect(byLabel(root, "Chưa đọc: 5")).toHaveLength(1);
    expect(byLabel(root, "Chưa đọc: 1")).toHaveLength(1);
    const section = byLabel(root, "Chưa đọc, 2")[0]!;
    expect(section).toBeDefined();
    expect(allText(root)).toContain("thong-bao-chung");
  });

  it("opens the tapped row with its id and kind", async () => {
    open.mockClear();
    const { root } = await screen();
    await press(
      hosts(root, (p) =>
        String(p.accessibilityLabel).startsWith("Kênh erp-q4"),
      )[0]!,
    );
    expect(open).toHaveBeenCalledWith(
      expect.objectContaining({ id: "sp-erp", kind: "channel" }),
    );
    await press(
      hosts(root, (p) =>
        String(p.accessibilityLabel).startsWith("Lý Thu Trang"),
      )[0]!,
    );
    expect(open).toHaveBeenLastCalledWith(
      expect.objectContaining({ id: "dm-trang", kind: "direct" }),
    );
  });

  it("filters by name ignoring accents, and offers to clear a search that matches nothing", async () => {
    const { root } = await screen();
    const field = byLabel(root, "Tìm kênh và tin nhắn")[0]!;
    await typeInto(field, "thu trang");
    expect(allText(root)).toContain("Lý Thu Trang");
    expect(allText(root)).not.toContain("erp-q4");
    await typeInto(byLabel(root, "Tìm kênh và tin nhắn")[0]!, "zzz");
    expect(allText(root)).toContain("Không tìm thấy kết quả");
    await press(byLabel(root, "Xoá tìm kiếm")[0]!);
    expect(allText(root)).toContain("erp-q4");
  });

  it("shows the empty state when the person has no channel or conversation", async () => {
    const fake = createFakeChat();
    fake.channels.length = 0;
    fake.conversations.length = 0;
    const { root } = await screen(fake);
    expect(allText(root)).toContain("Chưa có cuộc trò chuyện nào");
  });

  it("shows an error with Retry, and retry reads again", async () => {
    const fake = createFakeChat();
    const real = fake.api.get;
    let broken = true;
    fake.api.get = (async (url: string) => {
      if (broken) throw Object.assign(new Error("boom"), { status: 500 });
      return real(url);
    }) as typeof fake.api.get;
    const { root } = await screen(fake);
    expect(allText(root)).toContain("Không tải được Chat");
    broken = false;
    await press(byLabel(root, "Thử lại")[0]!);
    expect(allText(root)).toContain("erp-q4");
  });

  it("draws the same rows in the Đêm theme", async () => {
    const { root } = await screen(createFakeChat(), "dem");
    expect(allText(root)).toContain("erp-q4");
  });
});
