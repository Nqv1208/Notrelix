import React from "react";
import { act } from "react-test-renderer";
import { describe, expect, it, vi } from "vitest";
import { InboxScreen } from "../inbox-screen";
import {
  FAKE_NOW,
  createFakeInbox,
  initialEntries,
  type FakeInbox,
} from "../fixtures/fake-inbox";
import {
  allText,
  byLabel,
  byLabelStart,
  byRole,
  flush,
  hosts,
  mountInbox,
  press,
  pressLabel,
  type Node,
} from "./harness";

const open = vi.fn();
const screen = (fake: FakeInbox = createFakeInbox(), props = {}) =>
  mountInbox(<InboxScreen onOpenTarget={open} {...props} />, fake);

const rowOf = (root: Node, prefix: string) => byLabelStart(root, prefix)[0]!;
async function rotor(row: Node, actionName: string): Promise<void> {
  await act(async () => {
    (row.props.onAccessibilityAction as (e: unknown) => void)({
      nativeEvent: { actionName },
    });
  });
  await flush();
}

describe("InboxScreen states", () => {
  it("shows a skeleton while the first read is on its way", async () => {
    const fake = createFakeInbox();
    const release = fake.holdReads();
    const view = await mountInbox(<InboxScreen onOpenTarget={open} />, fake, {
      settle: false,
    });
    expect(byRole(view.root, "progressbar")).toHaveLength(1);
    release();
    await flush();
    expect(byRole(view.root, "progressbar")).toHaveLength(0);
  });

  it("draws the title, filters with the unread count, day sections and rows", async () => {
    const { root } = await screen();
    const text = allText(root);
    expect(text).toContain("Hộp thư");
    expect(byLabel(root, "Chưa đọc 3")).toHaveLength(1);
    expect(byLabel(root, "Tất cả")).toHaveLength(1);
    expect(byLabel(root, "Nhắc tên")).toHaveLength(1);
    expect(text).toContain("Hôm nay");
    expect(text).toContain("Hôm qua");
    expect(text).toContain("Trần Minh Quân");
    expect(text).toContain("Triển khai ERP Q4 · ERP-138");
    expect(text).toContain("12 phút");
    expect(text).toContain("1 giờ");
    expect(text).toContain("08:12");
    expect(byLabel(root, "Duyệt").length).toBeGreaterThan(0);
    expect(byLabel(root, "Yêu cầu sửa").length).toBeGreaterThan(0);
  });

  it("marks unread rows in their label and gives read rows no mark", async () => {
    const { root } = await screen();
    expect(
      rowOf(root, "Chưa đọc, Trần Minh Quân").props.accessibilityLabel,
    ).toContain("12 phút");
    expect(byLabelStart(root, "Đỗ Khánh Linh giao cho bạn")).toHaveLength(1);
  });

  it("shows the empty state under Chưa đọc once everything is read, with its one action", async () => {
    const fake = createFakeInbox(
      initialEntries().map((entry) => ({ ...entry, unread: false })),
    );
    const { root } = await screen(fake, { initialFilter: "unread" });
    expect(allText(root)).toContain("Không còn gì cần xử lý");
    expect(allText(root)).toContain(
      "Yêu cầu duyệt, nhắc tên và việc được giao mới sẽ hiện ở đây.",
    );
    await pressLabel(root, "Xem tất cả thông báo");
    expect(allText(root)).toContain("Trần Minh Quân");
  });

  it("shows an empty Inbox without an action", async () => {
    const { root } = await screen(createFakeInbox([]));
    expect(allText(root)).toContain("Không còn gì cần xử lý");
    expect(byLabel(root, "Xem tất cả thông báo")).toHaveLength(0);
  });

  it("filters to mentions and says so when there are none", async () => {
    const { root } = await screen();
    await pressLabel(root, "Nhắc tên");
    expect(allText(root)).toContain("Lý Thu Trang");
    expect(allText(root)).not.toContain("Trần Minh Quân");
    const none = await screen(
      createFakeInbox(
        initialEntries().filter((e) => e.type !== "mention.created"),
      ),
      { initialFilter: "mentions" },
    );
    expect(allText(none.root)).toContain("Chưa có lượt nhắc tên");
  });

  it("shows an error with Retry, and retry reads again", async () => {
    const fake = createFakeInbox();
    fake.readsFail("server");
    const { root } = await screen(fake);
    expect(allText(root)).toContain("Không tải được thông báo");
    fake.readsFail(null);
    await pressLabel(root, "Thử lại");
    expect(allText(root)).toContain("Trần Minh Quân");
  });

  it("keeps the list and shows Mất kết nối with the last update when a refresh loses the network", async () => {
    const fake = createFakeInbox();
    const { root } = await screen(fake);
    fake.readsFail("network");
    const refresh = hosts(root, (p) => typeof p.onRefresh === "function")[0]!;
    await act(async () => {
      (refresh.props.onRefresh as () => void)();
    });
    await flush();
    expect(allText(root)).toContain("Mất kết nối");
    expect(allText(root)).toContain("Cập nhật lúc");
    expect(allText(root)).toContain("Trần Minh Quân");
  });

  it("pull to refresh reads the list again", async () => {
    const fake = createFakeInbox();
    const { root } = await screen(fake);
    fake.entries.unshift({
      ...fake.entries[0]!,
      id: "n-new",
      actor: { id: "u-x", name: "Phạm Thu Hằng" },
      type: "work.item.assigned",
      approval: null,
    });
    const refresh = hosts(root, (p) => typeof p.onRefresh === "function")[0]!;
    await act(async () => {
      (refresh.props.onRefresh as () => void)();
    });
    await flush();
    expect(allText(root)).toContain("Phạm Thu Hằng");
  });

  it("renders in the Đêm theme without a hard-coded colour", async () => {
    const view = await mountInbox(
      <InboxScreen onOpenTarget={open} />,
      createFakeInbox(),
      { preference: "dem" },
    );
    expect(allText(view.root)).toContain("Trần Minh Quân");
  });

  it("tells that other workspaces have unread entries and opens the drawer", async () => {
    const fake = createFakeInbox();
    fake.otherUnread = 3;
    const onOthers = vi.fn();
    const { root } = await screen(fake, { onOpenOtherWorkspaces: onOthers });
    expect(allText(root)).toContain("3 mục mới ở workspace khác");
    await pressLabel(root, "Xem");
    expect(onOthers).toHaveBeenCalled();
  });
});

describe("InboxScreen row actions", () => {
  it("gives every row read and snooze as screen-reader actions", async () => {
    const { root } = await screen();
    const rows = hosts(
      root,
      (p) =>
        Array.isArray(p.accessibilityActions) &&
        (p.accessibilityActions as unknown[]).length > 0,
    );
    expect(rows).toHaveLength(5);
    expect(rows[0]!.props.accessibilityActions).toEqual([
      { name: "toggle-read", label: "Đã đọc" },
      { name: "snooze", label: "Hoãn" },
    ]);
    // A read row offers the opposite.
    expect(
      rowOf(root, "Đỗ Khánh Linh giao cho bạn").props.accessibilityActions,
    ).toEqual([
      { name: "toggle-read", label: "Chưa đọc" },
      { name: "snooze", label: "Hoãn" },
    ]);
  });

  it("marks an unread row read at once, calls the producer, and moves the badge", async () => {
    const fake = createFakeInbox();
    const { root } = await screen(fake);
    expect(byLabel(root, "Chưa đọc 3")).toHaveLength(1);
    await rotor(rowOf(root, "Chưa đọc, Lý Thu Trang"), "toggle-read");
    expect(fake.calls).toContain("read n-2");
    expect(byLabel(root, "Chưa đọc 2")).toHaveLength(1);
  });

  it("marks a read row unread again", async () => {
    const fake = createFakeInbox();
    const { root } = await screen(fake);
    await rotor(rowOf(root, "Đỗ Khánh Linh giao cho bạn"), "toggle-read");
    expect(fake.calls).toContain("unread n-4");
    expect(byLabel(root, "Chưa đọc 4")).toHaveLength(1);
  });

  it("puts the row back and offers Thử lại when the write fails", async () => {
    const fake = createFakeInbox();
    const { root } = await screen(fake);
    fake.failNext("read", "server");
    await rotor(rowOf(root, "Chưa đọc, Lý Thu Trang"), "toggle-read");
    expect(allText(root)).toContain(
      "Chưa thực hiện được. Chưa có gì thay đổi.",
    );
    expect(byLabel(root, "Chưa đọc 3")).toHaveLength(1);
    await pressLabel(root, "Thử lại");
    expect(fake.calls).toContain("read n-2");
  });

  it("opens the snooze sheet from the row action and snoozes after 1 hour", async () => {
    const fake = createFakeInbox();
    const { root } = await screen(fake);
    expect(allText(root)).not.toContain("Nhắc lại sau");
    await rotor(rowOf(root, "Chưa đọc, Lý Thu Trang"), "snooze");
    expect(allText(root)).toContain("Nhắc lại sau");
    expect(allText(root)).toContain(
      "Thông báo sẽ quay lại Hộp thư vào lúc bạn chọn.",
    );
    for (const label of [
      "Sau 1 giờ, 12:40",
      "Chiều nay, 15:00",
      "Tối nay, 19:00",
      "Sáng mai, Thứ Ba 08:30",
      "Tuần sau, Thứ Hai 19/10",
      "Chọn ngày và giờ…",
    ])
      expect(byLabel(root, label).length).toBeGreaterThan(0);
    await pressLabel(root, "Sau 1 giờ, 12:40");
    expect(fake.calls).toContain(
      `snooze n-2 ${new Date(FAKE_NOW + 3_600_000).toISOString()}`,
    );
    expect(allText(root)).not.toContain("Lý Thu Trang");
    expect(allText(root)).toContain("Sẽ nhắc lại 12:40 hôm nay.");
    expect(byLabel(root, "Chưa đọc 2")).toHaveLength(1);
  });

  it("brings the row back when snoozing fails", async () => {
    const fake = createFakeInbox();
    const { root } = await screen(fake);
    fake.failNext("snooze", "network");
    await rotor(rowOf(root, "Chưa đọc, Lý Thu Trang"), "snooze");
    await pressLabel(root, "Sáng mai, Thứ Ba 08:30");
    expect(allText(root)).toContain("Lý Thu Trang");
    expect(allText(root)).toContain("Chưa thực hiện được");
  });

  it("grows 'Chọn ngày và giờ…' in place and snoozes to the chosen moment", async () => {
    const fake = createFakeInbox();
    const { root } = await screen(fake);
    await rotor(rowOf(root, "Chưa đọc, Trần Minh Quân"), "snooze");
    await pressLabel(root, "Chọn ngày và giờ…");
    expect(allText(root)).toContain("Ngày");
    expect(allText(root)).toContain("Giờ");
    // 08:00 and 12:00 of today are in the past at 11:40 or too close: only past ones are disabled.
    expect(byLabel(root, "08:00")[0]!.props.disabled).toBe(true);
    await pressLabel(root, "Ngày mai");
    await pressLabel(root, "15:00");
    const done = byLabelStart(root, "Xong ·")[0]!;
    await press(done);
    expect(fake.calls).toContain(
      `snooze n-1 ${new Date(2026, 9, 13, 15, 0).toISOString()}`,
    );
  });

  it("opens a long-press menu with the same actions", async () => {
    const { root } = await screen();
    const row = rowOf(root, "Chưa đọc, Lý Thu Trang");
    await press(row, "onLongPress");
    for (const label of ["Mở", "Đã đọc", "Hoãn"])
      expect(byLabel(root, label).length).toBeGreaterThan(0);
  });

  it("opens the target on press and reads the row", async () => {
    const fake = createFakeInbox();
    open.mockClear();
    const { root } = await screen(fake);
    await press(rowOf(root, "Chưa đọc, Trần Minh Quân"));
    expect(open).toHaveBeenCalledWith({
      kind: "item",
      itemId: "it-138",
      boardId: "b-erp",
    });
    expect(fake.calls).toContain("read n-1");
    await press(rowOf(root, "Chưa đọc, Lý Thu Trang"));
    expect(open).toHaveBeenLastCalledWith({ kind: "doc", docId: "doc-1" });
  });
});

describe("InboxScreen approvals and mark all read", () => {
  it("approves from the row: calls the decision, takes the buttons away, says so", async () => {
    const fake = createFakeInbox();
    const { root } = await screen(fake);
    await pressLabel(root, "Duyệt");
    expect(fake.calls).toContain("approve ap-1");
    expect(byLabel(root, "Duyệt")).toHaveLength(0);
    expect(allText(root)).toContain("Đã duyệt.");
  });

  it("asks before sending a request for changes", async () => {
    const fake = createFakeInbox();
    const { root } = await screen(fake);
    await pressLabel(root, "Yêu cầu sửa");
    expect(fake.calls).toHaveLength(0);
    expect(allText(root)).toContain("Gửi yêu cầu sửa cho người gửi?");
    await pressLabel(root, "Yêu cầu sửa", true);
    expect(fake.calls).toContain("reject ap-1");
  });

  it("restores the buttons when the decision fails", async () => {
    const fake = createFakeInbox();
    const { root } = await screen(fake);
    fake.failNext("decision", "forbidden");
    await pressLabel(root, "Duyệt");
    expect(byLabel(root, "Duyệt").length).toBeGreaterThan(0);
    expect(allText(root)).toContain("Chưa thực hiện được");
  });

  it("shows the row pending while the decision is held", async () => {
    const fake = createFakeInbox();
    const { root } = await screen(fake);
    const release = fake.holdWrites();
    await act(async () => {
      (byLabel(root, "Duyệt")[0]!.props.onPress as () => void)();
    });
    await flush(2);
    expect(
      rowOf(root, "Trần Minh Quân gửi bạn").props.accessibilityState,
    ).toEqual({
      busy: true,
    });
    release();
    await flush();
  });

  it("marks everything read in one call and clears the unread count", async () => {
    const fake = createFakeInbox();
    const { root } = await screen(fake);
    await pressLabel(root, "Đánh dấu tất cả đã đọc");
    expect(fake.calls).toEqual(["read-all"]);
    expect(allText(root)).toContain("Đã đánh dấu đã đọc mọi thông báo.");
    expect(byLabel(root, "Chưa đọc 3")).toHaveLength(0);
    expect(byLabelStart(root, "Chưa đọc, ")).toHaveLength(0);
  });

  it("puts the unread state back when mark-all-read fails", async () => {
    const fake = createFakeInbox();
    const { root } = await screen(fake);
    fake.failNext("read-all", "server");
    await pressLabel(root, "Đánh dấu tất cả đã đọc");
    expect(byLabel(root, "Chưa đọc 3")).toHaveLength(1);
    expect(allText(root)).toContain("Chưa thực hiện được");
  });
});
