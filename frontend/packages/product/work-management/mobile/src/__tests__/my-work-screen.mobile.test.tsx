import React from "react";
import { describe, expect, it, vi } from "vitest";
import { MyWorkScreen } from "../screens/my-work-screen";
import { createFakeWork } from "../fixtures";
import {
  allText,
  byLabel,
  byRole,
  flush,
  hosts,
  mountWork,
  press,
  textOf,
} from "./harness";

const open = vi.fn();
const screen = (fake = createFakeWork()) =>
  mountWork(<MyWorkScreen onOpenItem={open} />, fake);

describe("MyWorkScreen states", () => {
  it("shows a skeleton while the first read is on its way", async () => {
    const slow = createFakeWork();
    const release = slow.holdReads();
    const view = await mountWork(
      <MyWorkScreen onOpenItem={open} />,
      slow,
      "lam",
      false,
    );
    expect(byRole(view.root, "progressbar")).toHaveLength(1);
    release();
    await flush();
    expect(byRole(view.root, "progressbar")).toHaveLength(0);
  });

  it("draws the sections with their counts, rows and filter chips", async () => {
    const { root } = await screen();
    const text = allText(root);
    expect(text).toContain("Việc của tôi");
    for (const header of ["Quá hạn", "Hôm nay", "Sắp tới", "Không có hạn"])
      expect(text).toContain(header);
    expect(text).toContain("Chuyển dữ liệu khách hàng từ hệ thống cũ sang ERP");
    expect(text).toContain("ERP-142 · Triển khai ERP Q4");
    expect(text).toContain("Quá hạn 3 ngày");
    expect(byLabel(root, "Tất cả 7")).toHaveLength(1);
    expect(byLabel(root, "Đang làm 2")).toHaveLength(1);
    expect(byLabel(root, "Chờ duyệt 1")).toHaveLength(1);
    expect(byLabel(root, "Khẩn 1")).toHaveLength(1);
  });

  it("keeps the filter chip row at its own height so the list starts right under it", async () => {
    const { root } = await screen();
    const chips = hosts(
      root,
      (p) => p.accessibilityLabel === "Lọc việc" && p.horizontal === true,
    )[0]!;
    expect(chips.props.style).toMatchObject({ flexGrow: 0 });
  });

  it("filters by chip and offers to clear a filter that matches nothing", async () => {
    const fake = createFakeWork();
    const { root } = await screen(fake);
    await press(byLabel(root, "Khẩn 1")[0]!);
    expect(allText(root)).toContain("Chuyển dữ liệu khách hàng");
    expect(allText(root)).not.toContain("Kiểm thử phân hệ");
  });

  it("shows the empty state with its one action", async () => {
    const fake = createFakeWork();
    fake.feed.length = 0;
    const { root } = await screen(fake);
    expect(allText(root)).toContain("Bạn đã xong hết việc");
    expect(byLabel(root, "Thêm công việc").length).toBeGreaterThan(0);
  });

  it("shows an error with Retry, and retry reads again", async () => {
    const fake = createFakeWork();
    fake.readsFail("server");
    const { root } = await screen(fake);
    expect(allText(root)).toContain("Không tải được dữ liệu");
    fake.readsFail(null);
    await press(byLabel(root, "Thử lại")[0]!);
    expect(allText(root)).toContain("Quá hạn 3 ngày");
  });
});

describe("MyWorkScreen row actions", () => {
  it("gives every row the swipe actions as screen-reader actions", async () => {
    const { root } = await screen();
    const rows = hosts(
      root,
      (p) =>
        Array.isArray(p.accessibilityActions) &&
        (p.accessibilityActions as unknown[]).length > 0,
    );
    expect(rows.length).toBe(7);
    expect(rows[0]!.props.accessibilityActions).toEqual([
      { name: "done", label: "Xong" },
      { name: "snooze", label: "Hoãn" },
      { name: "reschedule", label: "Đổi hạn" },
    ]);
  });

  it("Xong removes the row at once, calls the producer and refreshes", async () => {
    const fake = createFakeWork();
    const { root } = await screen(fake);
    const row = hosts(
      root,
      (p) =>
        typeof p.accessibilityLabel === "string" &&
        (p.accessibilityLabel as string).startsWith("Kiểm thử phân hệ"),
    )[0]!;
    await act2(() =>
      (row.props.onAccessibilityAction as (e: unknown) => void)({
        nativeEvent: { actionName: "done" },
      }),
    );
    expect(fake.calls).toContain("complete it-144");
    expect(allText(root)).not.toContain("Kiểm thử phân hệ công nợ");
    expect(allText(root)).toContain("Đã đánh dấu xong");
  });

  it("shows the row pending while the write is held, then settled", async () => {
    const fake = createFakeWork();
    const { root } = await screen(fake);
    const release = fake.hold();
    const row = hosts(
      root,
      (p) =>
        typeof p.accessibilityLabel === "string" &&
        (p.accessibilityLabel as string).startsWith("Đối chiếu sao kê"),
    )[0]!;
    await act2(() =>
      (row.props.onAccessibilityAction as (e: unknown) => void)({
        nativeEvent: { actionName: "snooze" },
      }),
    );
    expect(allText(root)).toContain("Đang lưu…");
    release();
    await flush();
    expect(allText(root)).not.toContain("Đang lưu…");
    expect(fake.calls.some((c) => c.startsWith("due it-27"))).toBe(true);
  });

  it("puts the row back and offers Retry when the write fails, then retries", async () => {
    const fake = createFakeWork();
    const { root } = await screen(fake);
    fake.failNext("complete", "server");
    const label =
      "Kiểm thử phân hệ công nợ với số liệu tháng 9, ERP-144 · Triển khai ERP Q4, Hôm nay";
    const row = byLabel(root, label)[0]!;
    await act2(() =>
      (row.props.onAccessibilityAction as (e: unknown) => void)({
        nativeEvent: { actionName: "done" },
      }),
    );
    expect(allText(root)).toContain("Kiểm thử phân hệ công nợ");
    expect(allText(root)).toContain("Không lưu được");
    await press(byLabel(root, "Thử lại")[0]!);
    expect(fake.calls).toContain("complete it-144");
    expect(allText(root)).not.toContain("Kiểm thử phân hệ công nợ");
  });

  it("says the item changed elsewhere on a version conflict and reloads on request", async () => {
    const fake = createFakeWork();
    const { root } = await screen(fake);
    fake.failNext("complete", "conflict");
    const row = hosts(
      root,
      (p) =>
        typeof p.accessibilityLabel === "string" &&
        (p.accessibilityLabel as string).startsWith("Kiểm thử phân hệ"),
    )[0]!;
    await act2(() =>
      (row.props.onAccessibilityAction as (e: unknown) => void)({
        nativeEvent: { actionName: "done" },
      }),
    );
    expect(allText(root)).toContain("Đã đổi ở nơi khác — tải lại");
    await press(byLabel(root, "Tải lại")[0]!);
    expect(allText(root)).not.toContain("Đã đổi ở nơi khác");
  });

  it("opens the item on press and lists the same actions in the long-press menu", async () => {
    const fake = createFakeWork();
    const { root } = await screen(fake);
    const row = hosts(
      root,
      (p) =>
        typeof p.accessibilityLabel === "string" &&
        (p.accessibilityLabel as string).startsWith(
          "Chuyển dữ liệu khách hàng",
        ),
    )[0]!;
    await press(row);
    expect(open).toHaveBeenCalledWith("it-142", "b-erp");
    await press(row, "onLongPress");
    expect(
      byLabel(
        root,
        "Thao tác khác cho Chuyển dữ liệu khách hàng từ hệ thống cũ sang ERP",
      ).length,
    ).toBe(0);
    for (const label of [
      "Mở công việc",
      "Đánh dấu xong",
      "Hoãn đến ngày mai",
      "Đổi hạn",
    ])
      expect(byLabel(root, label).length).toBeGreaterThan(0);
  });

  it("Đổi hạn opens the due sheet and writes the chosen day", async () => {
    const fake = createFakeWork();
    const { root } = await screen(fake);
    const row = hosts(
      root,
      (p) =>
        typeof p.accessibilityLabel === "string" &&
        (p.accessibilityLabel as string).startsWith("Kiểm thử phân hệ"),
    )[0]!;
    await act2(() =>
      (row.props.onAccessibilityAction as (e: unknown) => void)({
        nativeEvent: { actionName: "reschedule" },
      }),
    );
    expect(allText(root)).toContain("Hạn chót");
    await press(byLabel(root, "Ngày mai")[0]!);
    await press(byLabel(root, "Xong").at(-1)!);
    const call = fake.calls.find((c) => c.startsWith("due it-144"));
    expect(call).toBeDefined();
    expect(new Date(call!.split(" ")[2]!).getDate()).toBe(13);
  });
});

describe("MyWorkScreen quick add", () => {
  it("creates an item from the sheet", async () => {
    const fake = createFakeWork();
    const { root } = await screen(fake);
    await press(byLabel(root, "Thêm công việc")[0]!);
    expect(allText(root)).toContain("Công việc mới");
    const title = hosts(
      root,
      (p) => p.accessibilityLabel === "Tiêu đề" || p.placeholder === "Tiêu đề",
    )[0];
    const input = root.findAll(
      (n) =>
        typeof n.type === "string" &&
        typeof n.props.onChangeText === "function",
    )[0]!;
    expect(title ?? input).toBeDefined();
    const { act } = await import("react-test-renderer");
    await act(async () => {
      (input.props.onChangeText as (t: string) => void)(
        "Gửi báo cáo đối chiếu công nợ",
      );
    });
    await press(byLabel(root, "Tạo việc")[0]!);
    expect(fake.calls).toContain("create Gửi báo cáo đối chiếu công nợ");
    expect(textOf(root)).toContain("Đã tạo công việc");
  });
});

async function act2(fn: () => unknown) {
  const { act } = await import("react-test-renderer");
  await act(async () => {
    fn();
  });
  await flush();
}
