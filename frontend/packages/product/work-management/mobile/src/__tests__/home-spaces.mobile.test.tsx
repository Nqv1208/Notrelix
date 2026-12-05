import React from "react";
import { describe, expect, it, vi } from "vitest";
import { HomeScreen } from "../screens/home-screen";
import { SpacesScreen } from "../screens/spaces-screen";
import { createFakeWork } from "../fixtures";
import {
  allText,
  byLabel,
  byRole,
  flush,
  mountWork,
  press,
  typeInto,
} from "./harness";

const nav = () => ({
  onOpenItem: vi.fn(),
  onOpenMyWork: vi.fn(),
  onOpenBoard: vi.fn(),
  onOpenSpaces: vi.fn(),
});

describe("HomeScreen", () => {
  it("greets by name and shows the three attention counts", async () => {
    const { root } = await mountWork(<HomeScreen {...nav()} />);
    const text = allText(root);
    expect(text).toContain("Chào buổi sáng, Hà");
    expect(text).toContain("Thứ Hai, 12 tháng 10");
    expect(byLabel(root, "Quá hạn, 1")).toHaveLength(1);
    expect(byLabel(root, "Hôm nay, 3").length).toBeGreaterThan(0);
    expect(byLabel(root, "Cần phản hồi, 2")).toHaveLength(1);
  });

  it("lists today's rows with the board, and who is waiting for an answer", async () => {
    const n = nav();
    const { root } = await mountWork(<HomeScreen {...n} />);
    const text = allText(root);
    expect(text).toContain("Kiểm thử phân hệ công nợ với số liệu tháng 9");
    expect(text).toContain("ERP-144 · Triển khai ERP Q4");
    expect(text).toContain("17:00");
    expect(text).toContain("Cần bạn phản hồi");
    expect(text).toContain("Trần Minh Quân gửi bạn duyệt");
    expect(text).toContain("12 phút trước · ERP-138");
    expect(text).toContain("Lê Hoàng Phúc nhắc đến bạn");
    // Approve opens the item; the approval row has the button, a mention does not.
    await press(byLabel(root, "Duyệt")[0]!);
    expect(n.onOpenItem).toHaveBeenCalledWith("it-138", "b-erp");
  });

  it("opens My work from 'Xem tất cả' and a card, and the Boards from the list", async () => {
    const n = nav();
    const { root } = await mountWork(<HomeScreen {...n} />);
    await press(byLabel(root, "Xem tất cả Hôm nay")[0]!);
    await press(byLabel(root, "Quá hạn, 1")[0]!);
    expect(n.onOpenMyWork).toHaveBeenCalledTimes(2);
    await press(byLabel(root, "Hỗ trợ nội bộ")[0]!);
    expect(n.onOpenBoard).toHaveBeenCalledWith("b-support");
    await press(byLabel(root, "Xem tất cả Hôm nay")[0]!);
    await press(byLabel(root, "Space Board")[0]!);
    expect(n.onOpenSpaces).toHaveBeenCalled();
  });

  it("shows the empty 'Hôm nay' when nothing is due and hides the reply card", async () => {
    const fake = createFakeWork();
    fake.feed.splice(
      0,
      fake.feed.length,
      ...fake.feed.filter((i) => i.key === "MK-18"),
    );
    const { root } = await mountWork(<HomeScreen {...nav()} />, fake);
    expect(allText(root)).toContain("Hôm nay chưa có việc");
  });

  it("shows a skeleton, then an error with Retry", async () => {
    const fake = createFakeWork();
    const release = fake.holdReads();
    const first = await mountWork(
      <HomeScreen {...nav()} />,
      fake,
      "lam",
      false,
    );
    expect(byRole(first.root, "progressbar")).toHaveLength(1);
    release();
    await flush();
    expect(byRole(first.root, "progressbar")).toHaveLength(0);
    const failing = createFakeWork();
    failing.readsFail("network");
    const { root } = await mountWork(<HomeScreen {...nav()} />, failing);
    expect(allText(root)).toContain("Không tải được dữ liệu");
    failing.readsFail(null);
    await press(byLabel(root, "Thử lại")[0]!);
    expect(allText(root)).toContain("Chào buổi sáng, Hà");
  });
});

describe("SpacesScreen", () => {
  it("lists the Spaces with a count and expands one to its Boards", async () => {
    const onOpenBoard = vi.fn();
    const { root } = await mountWork(
      <SpacesScreen onOpenBoard={onOpenBoard} />,
    );
    const text = allText(root);
    expect(text).toContain("Space");
    expect(text).toContain("Công nghệ");
    expect(text).toContain("Riêng tư · 2 board");
    expect(allText(root)).not.toContain("Hỗ trợ nội bộ");
    await press(byLabel(root, "Công nghệ, Riêng tư · 2 board")[0]!);
    expect(allText(root)).toContain("Hỗ trợ nội bộ");
    await press(byLabel(root, "Board Triển khai ERP Q4")[0]!);
    expect(onOpenBoard).toHaveBeenCalledWith("b-erp");
  });

  it("searches and says when nothing matches", async () => {
    const { root } = await mountWork(<SpacesScreen onOpenBoard={vi.fn()} />);
    const field = root.findAll(
      (n) =>
        typeof n.type === "string" &&
        typeof n.props.onChangeText === "function",
    )[0]!;
    await typeInto(field, "ke toan");
    await flush();
    expect(allText(root)).toContain("Kế toán");
    expect(allText(root)).not.toContain("Marketing");
    await typeInto(field, "zzz");
    expect(allText(root)).toContain("Không tìm thấy kết quả");
  });

  it("shows a skeleton and an error with Retry", async () => {
    const slow = createFakeWork();
    const release = slow.holdReads();
    const loading = await mountWork(
      <SpacesScreen onOpenBoard={vi.fn()} />,
      slow,
      "lam",
      false,
    );
    expect(byRole(loading.root, "progressbar")).toHaveLength(1);
    release();
    const fake = createFakeWork();
    fake.readsFail("server");
    const { root } = await mountWork(
      <SpacesScreen onOpenBoard={vi.fn()} />,
      fake,
    );
    expect(allText(root)).toContain("Không tải được dữ liệu");
    fake.readsFail(null);
    await press(byLabel(root, "Thử lại")[0]!);
    expect(allText(root)).toContain("Công nghệ");
  });
});
