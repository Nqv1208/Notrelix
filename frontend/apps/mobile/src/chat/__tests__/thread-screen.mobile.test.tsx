import React from "react";
import { describe, expect, it, vi } from "vitest";
import { act } from "react-test-renderer";
import { ThreadScreen } from "../screens/thread-screen";
import { createFakeChat, type FakeChat } from "../fixtures/fake-chat";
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
} from "./harness";

const back = vi.fn();
const open = (fake: FakeChat = createFakeChat(), rootId = "m2") =>
  mountChat(<ThreadScreen rootId={rootId} onBack={back} />, { fake });
const field = (root: Parameters<typeof byLabel>[0]) =>
  byLabel(root, "Trả lời trong thread").find((n) => n.props.onChangeText)!;

describe("ThreadScreen", () => {
  it("shows a skeleton while the thread is on its way", async () => {
    const fake = createFakeChat();
    const release = fake.hold();
    const view = await mountChat(<ThreadScreen rootId="m2" onBack={back} />, {
      fake,
      settle: false,
    });
    expect(byRole(view.root, "progressbar").length).toBeGreaterThan(0);
    release();
    await flush();
  });

  it("pins the parent above the replies with their count, as the board draws it", async () => {
    const { root } = await open();
    const text = allText(root);
    expect(text).toContain("Thread");
    expect(text).toContain("# erp-q4");
    expect(text.indexOf("Em đã đối chiếu xong 200 khách")).toBeLessThan(
      text.indexOf("3 trả lời"),
    );
    expect(text.indexOf("3 trả lời")).toBeLessThan(
      text.indexOf("Danh sách 2 khách lệch"),
    );
    expect(text).toContain("khach-lech-mst.xlsx");
    expect(text).toContain("48 KB");
    expect(byLabel(root, "👍 2, bạn đã bày tỏ")).toHaveLength(1);
    expect(byLabel(root, "Gửi cả vào kênh")).toHaveLength(1);
  });

  it("goes back to the channel", async () => {
    const { root } = await open();
    await press(byLabel(root, "Quay lại, # erp-q4")[0]!);
    expect(back).toHaveBeenCalled();
  });

  it("shows an error with Retry when the thread cannot be read", async () => {
    const fake = createFakeChat();
    const real = fake.api.get;
    let broken = true;
    fake.api.get = (async (url: string) => {
      if (broken && url.startsWith("/threadReplies"))
        throw Object.assign(new Error("x"), { status: 500 });
      return real(url);
    }) as typeof fake.api.get;
    const { root } = await open(fake);
    expect(allText(root)).toContain("Không mở được thread");
    broken = false;
    await press(byLabel(root, "Thử lại")[0]!);
    expect(allText(root)).toContain("Danh sách 2 khách lệch");
  });

  it("replies: the line shows at once as sending, then joins the replies", async () => {
    const view = await open();
    await typeInto(field(view.root), "Mình đã gộp xong");
    const release = view.fake.hold();
    // The pending line comes from the mutation state, which TanStack announces on a timer; the held
    // fake keeps the reply unanswered, so waiting for that timer cannot skip the "sending" state.
    await press(byLabel(view.root, "Gửi")[0]!);
    expect(allText(view.root)).toContain("Mình đã gộp xong");
    expect(allText(view.root)).toContain("Đang gửi…");
    release();
    await flush();
    expect(allText(view.root)).toContain("Mình đã gộp xong");
    expect(allText(view.root)).not.toContain("Đang gửi…");
    expect(allText(view.root)).toContain("4 trả lời");
  });

  it("keeps a failed reply with Retry and Delete", async () => {
    const view = await open();
    view.fake.failNext("reply", "network");
    await typeInto(field(view.root), "Trả lời lỗi");
    await pressLabel(view.root, "Gửi");
    expect(allText(view.root)).toContain("Không gửi được");
    await pressLabel(view.root, "Gửi lại");
    expect(allText(view.root)).not.toContain("Không gửi được");
    expect(allText(view.root)).toContain("4 trả lời");
  });

  it("drops a failed reply with Delete", async () => {
    const view = await open();
    view.fake.failNext("reply", "server");
    await typeInto(field(view.root), "Bỏ trả lời");
    await pressLabel(view.root, "Gửi");
    await pressLabel(view.root, "Xoá");
    expect(allText(view.root)).not.toContain("Bỏ trả lời");
  });

  it("sends to the channel as well when the switch is on", async () => {
    const view = await open();
    const sw = byLabel(view.root, "Gửi cả vào kênh")[0]!;
    expect(sw.props.accessibilityState).toEqual({ checked: false });
    await press(sw);
    expect(
      byLabel(view.root, "Gửi cả vào kênh")[0]!.props.accessibilityState,
    ).toEqual({ checked: true });
    const post = vi.spyOn(view.fake.api, "post");
    await typeInto(field(view.root), "Cả kênh cùng thấy");
    await pressLabel(view.root, "Gửi");
    expect(post).toHaveBeenCalledWith(
      expect.stringContaining("threadReplies"),
      expect.objectContaining({ alsoSendToChannel: true }),
      expect.anything(),
    );
  });

  it("offers no thread reply inside a thread, but reactions and the rest", async () => {
    const view = await open();
    const row = hosts(
      view.root,
      (p) =>
        String(p.accessibilityLabel).includes("Ok, chiều nay") &&
        typeof p.onLongPress === "function",
    )[0]!;
    await press(row, "onLongPress");
    const text = allText(view.root);
    expect(text).not.toContain("Trả lời trong thread");
    expect(text).toContain("Sửa tin nhắn");
    expect(byLabel(view.root, "Bày tỏ ❤️")).toHaveLength(1);
  });

  it("toggles a reaction on a reply", async () => {
    const view = await open();
    await pressLabel(view.root, "👍 2, bạn đã bày tỏ");
    expect(byLabel(view.root, "👍 1")).toHaveLength(1);
  });
});
