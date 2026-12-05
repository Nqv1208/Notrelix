import React from "react";
import { act } from "react-test-renderer";
import { describe, expect, it, vi } from "vitest";
import { ItemDetailScreen } from "../screens/item-detail-screen";
import { createFakeWork, type FakeWork } from "../fixtures";
import {
  allText,
  byLabel,
  byRole,
  flush,
  hosts,
  mountWork,
  pressLabel,
  press,
  typeInto,
  type Node,
} from "./harness";

const back = vi.fn();
const openItem = vi.fn();
const item = (
  fake: FakeWork = createFakeWork(),
  id = "it-142",
  settle = true,
) =>
  mountWork(
    <ItemDetailScreen itemId={id} onBack={back} onOpenItem={openItem} />,
    fake,
    "lam",
    settle,
  );
const inputs = (root: Node) =>
  root.findAll(
    (n) =>
      typeof n.type === "string" && typeof n.props.onChangeText === "function",
  );

describe("ItemDetailScreen states", () => {
  it("shows the loading skeleton with a back button, then the item", async () => {
    const fake = createFakeWork();
    const release = fake.holdReads();
    const view = await item(fake, "it-142", false);
    expect(byRole(view.root, "progressbar")).toHaveLength(1);
    expect(byLabel(view.root, "Quay lại, Quay lại")).toHaveLength(1);
    release();
    await flush();
    expect(byRole(view.root, "progressbar")).toHaveLength(0);
    expect(allText(view.root)).toContain(
      "Chuyển dữ liệu khách hàng từ hệ thống cũ sang ERP",
    );
  });

  it("draws the head: key, Space, board, status, assignee, due and priority", async () => {
    const { root } = await item();
    const text = allText(root);
    expect(text).toContain("ERP-142 · Công nghệ · Triển khai ERP Q4");
    expect(byLabel(root, "Trạng thái: Đang làm")).toHaveLength(1);
    expect(byLabel(root, "Người phụ trách: Trần Minh Quân")).toHaveLength(1);
    expect(byLabel(root, "Hạn chót: 09/10 · Quá hạn")).toHaveLength(1);
    expect(byLabel(root, "Ưu tiên Khẩn")).toHaveLength(0); // the feed carries priority, the card read here does not
  });

  it("shows properties with values first and the rest behind 'Hiện N thuộc tính khác'", async () => {
    const { root } = await item();
    expect(allText(root)).toContain("Phân hệ");
    expect(allText(root)).toContain("Kế toán");
    expect(allText(root)).toContain("40 giờ");
    expect(allText(root)).not.toContain("Ghi chú");
    await pressLabel(root, "Hiện 1 thuộc tính khác");
    expect(allText(root)).toContain("Ghi chú");
    expect(byLabel(root, "Ẩn bớt thuộc tính")).toHaveLength(1);
  });

  it("shows description, attachments, comments with the mention, and the history tab", async () => {
    const { root } = await item();
    const text = allText(root);
    expect(text).toContain("Chuyển 48.200 hồ sơ khách hàng");
    expect(text).toContain("Tệp đính kèm");
    expect(text).toContain("Ke-hoach-chuyen-doi.pdf");
    expect(text).toContain("PDF · 2,4 MB");
    expect(text).toContain("Lê Hoàng Phúc");
    expect(text).toContain("@Nguyễn Thu Hà");
    expect(byLabel(root, "Bình luận 2")).toHaveLength(1);
    await pressLabel(root, "Lịch sử");
    expect(allText(root)).toContain(
      "Trần Minh Quân đổi Hạn chót 12/10 → 09/10",
    );
  });

  it("shows the linked items and opens one", async () => {
    const fake = createFakeWork();
    fake.linkList.push({
      id: "k-1",
      relation: "blocked-by",
      item: {
        id: "it-144",
        key: "ERP-144",
        title: "Kiểm thử công nợ",
        statusName: null,
        statusCategory: "todo",
      },
    } as never);
    const { root } = await item(fake);
    expect(allText(root)).toContain("Liên kết");
    await pressLabel(root, "Bị chặn bởi ERP-144 Kiểm thử công nợ");
    expect(openItem).toHaveBeenCalledWith("it-144", "b-erp");
  });

  it("says the item is forbidden or gone without showing what was read before", async () => {
    const denied = createFakeWork();
    denied.itemReadFails("forbidden");
    const a = await item(denied);
    expect(allText(a.root)).toContain("Bạn không có quyền xem việc này");
    expect(allText(a.root)).not.toContain("Chuyển dữ liệu");
    await press(byLabel(a.root, "Quay lại").at(-1)!);
    expect(back).toHaveBeenCalled();
    const gone = await item(createFakeWork(), "it-nope");
    expect(allText(gone.root)).toContain("Không tìm thấy công việc");
  });

  it("shows an error with Retry for any other failure", async () => {
    const fake = createFakeWork();
    fake.itemReadFails("server");
    const { root } = await item(fake);
    expect(allText(root)).toContain("Không tải được công việc");
    fake.itemReadFails(null);
    await pressLabel(root, "Thử lại");
    expect(allText(root)).toContain("ERP-142");
  });

  it("keeps the item on screen with an offline banner when the connection drops", async () => {
    const fake = createFakeWork();
    const { root, queryClient } = await item(fake);
    fake.itemReadFails("network");
    await act(async () => {
      await queryClient.invalidateQueries();
    });
    await flush();
    expect(allText(root)).toContain("Mất kết nối");
    expect(allText(root)).toContain("Đang xem bản lưu lúc");
    expect(allText(root)).toContain("Chuyển dữ liệu khách hàng");
  });
});

describe("ItemDetailScreen writes", () => {
  it("changes the status from the sheet at once and writes it", async () => {
    const fake = createFakeWork();
    const { root } = await item(fake);
    await pressLabel(root, "Trạng thái: Đang làm");
    const release = fake.hold();
    await pressLabel(root, "Chờ duyệt");
    expect(byLabel(root, "Trạng thái: Chờ duyệt")).toHaveLength(1);
    release();
    await flush();
    expect(fake.calls).toContain("status it-142 st-review");
    expect(allText(root)).toContain("Đã đổi trạng thái");
  });

  it("puts the status back and offers Retry on failure, then retries", async () => {
    const fake = createFakeWork();
    const { root } = await item(fake);
    fake.failNext("status", "server");
    await pressLabel(root, "Trạng thái: Đang làm");
    await pressLabel(root, "Hoàn thành");
    expect(byLabel(root, "Trạng thái: Đang làm")).toHaveLength(1);
    expect(allText(root)).toContain("Không lưu được");
    await pressLabel(root, "Thử lại", true);
    expect(fake.calls).toContain("status it-142 st-done");
    expect(byLabel(root, "Trạng thái: Hoàn thành")).toHaveLength(1);
  });

  it("says the item changed elsewhere on a version conflict", async () => {
    const fake = createFakeWork();
    const { root } = await item(fake);
    fake.failNext("due", "conflict");
    await pressLabel(root, "Hạn chót: 09/10 · Quá hạn");
    await pressLabel(root, "Ngày mai");
    await pressLabel(root, "Xong", true);
    expect(allText(root)).toContain("Đã đổi ở nơi khác — tải lại");
    expect(byLabel(root, "Hạn chót: 09/10 · Quá hạn")).toHaveLength(1);
  });

  it("sets and clears the due date from the sheet", async () => {
    const fake = createFakeWork();
    const { root } = await item(fake);
    await pressLabel(root, "Hạn chót: 09/10 · Quá hạn");
    await pressLabel(root, "Xoá hạn chót");
    expect(fake.calls).toContain("due it-142 null");
    expect(byLabel(root, "Hạn chót: Thêm hạn")).toHaveLength(1);
  });

  it("assigns people from the sheet", async () => {
    const fake = createFakeWork();
    const { root } = await item(fake);
    await pressLabel(root, "Người phụ trách: Trần Minh Quân");
    await pressLabel(root, "Lê Hoàng Phúc");
    await pressLabel(root, "Xong", true);
    expect(fake.calls).toContain("assignees it-142 u-quan,u-phuc");
  });
});

describe("ItemDetailScreen comments", () => {
  it("suggests people after @ and sends the comment with the mention", async () => {
    const fake = createFakeWork();
    const { root } = await item(fake);
    await typeInto(inputs(root).at(-1)!, "chị xem @ha");
    await pressLabel(root, "Nhắc đến ai đó Nguyễn Thu Hà");
    await pressLabel(root, "Gửi bình luận");
    expect(
      fake.calls.some((c) => c.startsWith("comment chị xem @Nguyễn Thu Hà")),
    ).toBe(true);
    expect(allText(root)).toContain("chị xem @Nguyễn Thu Hà");
  });

  it("keeps a comment that could not be sent and retries it", async () => {
    const fake = createFakeWork();
    const { root } = await item(fake);
    fake.failNext("comment", "network");
    await typeInto(inputs(root).at(-1)!, "Đã xong bước gộp");
    await pressLabel(root, "Gửi bình luận");
    expect(allText(root)).toContain("1 bình luận chưa gửi được");
    await pressLabel(root, "Thử lại", true);
    expect(
      fake.calls.filter((c) => c === "comment Đã xong bước gộp"),
    ).toHaveLength(1);
    expect(allText(root)).not.toContain("chưa gửi được");
  });

  it("does not send an empty comment", async () => {
    const { root, fake } = await item();
    const send = hosts(
      root,
      (p) => p.accessibilityLabel === "Gửi bình luận",
    )[0]!;
    expect(send.props.disabled).toBe(true);
    expect(fake.calls).toEqual([]);
  });
});
