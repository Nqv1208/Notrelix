import React from "react";
import { act } from "react-test-renderer";
import { afterEach, describe, expect, it, vi } from "vitest";
import { BoardScreen } from "../screens/board-screen";
import { createFakeWork, type FakeWork } from "../fixtures";
import {
  allText,
  byLabel,
  byRole,
  flush,
  hosts,
  mountWork,
  press,
  pressLabel,
  textOf,
  typeInto,
  type Node,
} from "./harness";

const back = vi.fn();
const open = vi.fn();
const web = vi.fn();
const copyBoard = vi.fn();
const copyItem = vi.fn();

const mounted: (() => void)[] = [];
// A board view registers what it reads in module state until it unmounts: leave nothing for the next test.
afterEach(async () => {
  while (mounted.length) mounted.pop()!();
  await flush(2);
});

const board = async (
  fake: FakeWork = createFakeWork(),
  props: Partial<React.ComponentProps<typeof BoardScreen>> = {},
  settle = true,
) => {
  const view = await mountBoard(fake, props, settle);
  mounted.push(view.unmount);
  return view;
};

const mountBoard = (
  fake: FakeWork,
  props: Partial<React.ComponentProps<typeof BoardScreen>>,
  settle: boolean,
) =>
  mountWork(
    <BoardScreen
      boardId="b-erp"
      onBack={back}
      onOpenItem={open}
      onOpenOnWeb={web}
      onCopyBoardLink={copyBoard}
      onCopyItemLink={copyItem}
      {...props}
    />,
    fake,
    "lam",
    settle,
  );

const IT142 =
  "Chuyển dữ liệu khách hàng từ hệ thống cũ sang ERP, ERP-142, Quá hạn 3 ngày";
const IT149 = "Tối ưu truy vấn báo cáo công nợ, ERP-149, Thứ Năm";

/** The pressable that carries the row or card (not its a11y wrapper). */
const card = (root: Node, label: string) =>
  hosts(
    root,
    (p) =>
      p.accessibilityLabel === label && typeof p.onLongPress === "function",
  )[0]!;

const act2 = async (fn: () => void) => {
  await act(async () => {
    fn();
  });
  await flush();
};

const lane = (root: Node, key: string) =>
  hosts(root, (p) => p.testID === `lane-${key}`)[0]!;

describe("BoardScreen list", () => {
  it("shows a skeleton while the board is on its way", async () => {
    const fake = createFakeWork();
    const release = fake.holdReads();
    const view = await board(fake, {}, false);
    expect(byRole(view.root, "progressbar").length).toBeGreaterThan(0);
    release();
    await flush();
    expect(allText(view.root)).toContain("Triển khai ERP Q4");
  });

  it("draws the header, view switch, filters and the status sections with counts", async () => {
    const { root } = await board();
    const text = allText(root);
    expect(text).toContain("Triển khai ERP Q4");
    expect(text).toContain("Công nghệ · 9 việc");
    expect(byLabel(root, "Chế độ xem")).toHaveLength(1);
    for (const view of ["Danh sách", "Kanban", "Lịch"])
      expect(byLabel(root, view)).toHaveLength(1);
    expect(byLabel(root, "Quay lại Công nghệ")).toHaveLength(1);
    for (const section of [
      "Cần làm, 3",
      "Đang làm, 3",
      "Chờ duyệt, 1",
      "Hoàn thành, 2",
    ])
      expect(byLabel(root, section).length).toBeGreaterThan(0);
    expect(byLabel(root, IT142).length).toBeGreaterThan(0);
    // The Done section is collapsed until the board option shows it.
    expect(allText(root)).not.toContain("Khảo sát quy trình mua hàng");
  });

  it("filters by chip, combines chips, and offers to clear filters that match nothing", async () => {
    const { root } = await board();
    expect(byLabel(root, "Của tôi")).toHaveLength(1);
    expect(byLabel(root, "Quá hạn 1")).toHaveLength(1);
    expect(byLabel(root, "Khẩn 1")).toHaveLength(1);
    await press(byLabel(root, "Của tôi")[0]!);
    expect(allText(root)).toContain("Kiểm thử phân hệ công nợ");
    expect(allText(root)).not.toContain("Tối ưu truy vấn báo cáo");
    await press(byLabel(root, "Khẩn 1")[0]!);
    expect(allText(root)).toContain("Không có việc nào khớp");
    await press(byLabel(root, "Bỏ lọc")[0]!);
    expect(allText(root)).toContain("Tối ưu truy vấn báo cáo");
  });

  it("opens a card and gives every row the swipe actions as screen-reader actions", async () => {
    const { root } = await board();
    open.mockClear();
    await press(card(root, IT142));
    expect(open).toHaveBeenCalledWith("it-142", "b-erp");
    const rows = hosts(
      root,
      (p) =>
        Array.isArray(p.accessibilityActions) &&
        (p.accessibilityActions as { name: string }[]).some(
          (a) => a.name === "done",
        ),
    );
    expect(rows.length).toBeGreaterThanOrEqual(6);
    const names = (
      rows[0]!.props.accessibilityActions as { name: string }[]
    ).map((a) => a.name);
    for (const name of ["done", "snooze", "reschedule", "assign", "status"])
      expect(names).toContain(name);
  });
});

describe("BoardScreen paged lanes", () => {
  it("reads the rest of a lane on request, in the list", async () => {
    const fake = createFakeWork();
    fake.pageDoingLane();
    const { root } = await board(fake);
    expect(byLabel(root, "Đang làm, 5").length).toBeGreaterThan(0);
    expect(allText(root)).not.toContain("Rà soát hợp đồng nhà cung cấp");
    await press(byLabel(root, "Hiện thêm 2 việc")[0]!);
    expect(allText(root)).toContain("Rà soát hợp đồng nhà cung cấp");
    expect(allText(root)).toContain("Lập kế hoạch đào tạo người dùng");
    expect(byLabel(root, "Hiện thêm 2 việc")).toHaveLength(0);
  });

  it("says when a page could not be read and reads it again on a press, in a Kanban lane", async () => {
    const fake = createFakeWork();
    fake.pageDoingLane({ failPage: true });
    const { root } = await board(fake, { initialView: "kanban" });
    expect(textOf(lane(root, "st-doing"))).not.toContain("Rà soát hợp đồng");
    await press(byLabel(root, "Hiện thêm 2 việc")[0]!);
    expect(byLabel(root, "Không tải thêm được. Chạm để thử lại")).toHaveLength(
      1,
    );
    await press(byLabel(root, "Không tải thêm được. Chạm để thử lại")[0]!);
    expect(textOf(lane(root, "st-doing"))).toContain(
      "Rà soát hợp đồng nhà cung cấp",
    );
  });
});

describe("BoardScreen states", () => {
  it("shows an error with Retry, and retry reads the board again", async () => {
    const fake = createFakeWork();
    fake.readsFail("server");
    const { root } = await board(fake);
    expect(allText(root)).toContain("Không tải được board");
    fake.readsFail(null);
    await press(byLabel(root, "Thử lại")[0]!);
    expect(allText(root)).toContain("Công nghệ · 9 việc");
  });

  it("says so, and shows nothing of the board, when access is forbidden", async () => {
    const fake = createFakeWork();
    fake.readsFail("forbidden");
    const { root } = await board(fake);
    expect(allText(root)).toContain("Bạn không có quyền xem board này");
    expect(allText(root)).not.toContain("Triển khai ERP Q4");
  });

  it("says the board was not found", async () => {
    const { root } = await board(createFakeWork(), { boardId: "b-gone" });
    expect(allText(root)).toContain("Không tìm thấy board");
  });

  it("shows the empty board with its one action", async () => {
    const fake = createFakeWork();
    fake.feed.length = 0;
    fake.boardOnly.length = 0;
    const { root } = await board(fake);
    expect(allText(root)).toContain("Board chưa có việc nào");
    expect(byLabel(root, "Thêm công việc").length).toBeGreaterThan(0);
  });

  it("keeps the board and shows the offline banner when a refresh loses the connection", async () => {
    const fake = createFakeWork();
    const view = await board(fake);
    fake.readsFail("network");
    await act(async () => {
      await view.queryClient.invalidateQueries();
    });
    await flush();
    expect(allText(view.root)).toContain("Mất kết nối");
    expect(allText(view.root)).toContain("Tối ưu truy vấn báo cáo");
  });

  it("hides the add button and every write action from a viewer", async () => {
    const fake = createFakeWork();
    fake.setLevel("viewer");
    const { root } = await board(fake);
    expect(byLabel(root, "Thêm công việc")).toHaveLength(0);
    const row = hosts(
      root,
      (p) =>
        p.accessibilityLabel === IT142 && Array.isArray(p.accessibilityActions),
    )[0]!;
    const names = (row.props.accessibilityActions as { name: string }[]).map(
      (a) => a.name,
    );
    expect(names).toEqual(["open", "copy-link"]);
  });
});

describe("BoardScreen Kanban", () => {
  it("draws the status tablist and one lane per screen, with its cards", async () => {
    const { root } = await board(createFakeWork(), { initialView: "kanban" });
    const tabs = byLabel(root, "Cột trạng thái")[0]!;
    expect(tabs.props.accessibilityRole).toBe("tablist");
    for (const tab of [
      "Cần làm, 3",
      "Đang làm, 3",
      "Chờ duyệt, 1",
      "Hoàn thành, 2",
    ])
      expect(byLabel(root, tab)).toHaveLength(1);
    expect(byLabel(root, "Đang làm, 3")[0]!.props.accessibilityState).toEqual({
      selected: false,
    });
    expect(byLabel(root, "Cần làm, 3")[0]!.props.accessibilityState).toEqual({
      selected: true,
    });
    const doing = textOf(lane(root, "st-doing"));
    expect(doing).toContain("ERP-142");
    expect(doing).toContain("2/5");
    expect(doing).toContain("Quá hạn 3 ngày");
  });

  it("moves to a lane when its tab is chosen", async () => {
    const { root } = await board(createFakeWork(), { initialView: "kanban" });
    await press(byLabel(root, "Đang làm, 3")[0]!);
    expect(byLabel(root, "Đang làm, 3")[0]!.props.accessibilityState).toEqual({
      selected: true,
    });
  });

  it("follows the pager when a lane is swiped to", async () => {
    const { root } = await board(createFakeWork(), { initialView: "kanban" });
    const pager = hosts(root, (p) => p.pagingEnabled === true)[0]!;
    await act2(() =>
      (pager.props.onMomentumScrollEnd as (e: unknown) => void)({
        nativeEvent: { contentOffset: { x: 390 * 2 } },
      }),
    );
    expect(byLabel(root, "Chờ duyệt, 1")[0]!.props.accessibilityState).toEqual({
      selected: true,
    });
  });

  it("opens the long-press menu with the lifted card and every action of Board-ContextMenu", async () => {
    const fake = createFakeWork();
    const { root } = await board(fake, { initialView: "kanban" });
    await press(card(root, IT149), "onLongPress");
    for (const item of [
      "Mở toàn trang",
      "Giao cho…",
      "Đổi hạn…",
      "Chuyển trạng thái…",
      "Bình luận",
      "Đánh dấu xong",
      "Sao chép liên kết",
    ])
      expect(byLabel(root, item).length, item).toBeGreaterThan(0);
    expect(byLabel(root, "Theo dõi")).toHaveLength(1);
  });

  it("follows an item from the menu and then offers to unfollow", async () => {
    const fake = createFakeWork();
    const { root } = await board(fake, { initialView: "kanban" });
    await press(card(root, IT149), "onLongPress");
    await press(byLabel(root, "Theo dõi")[0]!);
    expect(fake.calls).toContain("follow it-149 true");
    expect(allText(root)).toContain("Đã theo dõi việc này");
    await press(card(root, IT149), "onLongPress");
    expect(byLabel(root, "Bỏ theo dõi")).toHaveLength(1);
  });

  it("copies the item link from the menu", async () => {
    const { root } = await board(createFakeWork(), { initialView: "kanban" });
    await press(card(root, IT149), "onLongPress");
    await press(byLabel(root, "Sao chép liên kết")[0]!);
    expect(copyItem).toHaveBeenCalledWith("it-149");
  });

  it("opens the full page from the menu", async () => {
    open.mockClear();
    const { root } = await board(createFakeWork(), { initialView: "kanban" });
    await press(card(root, IT149), "onLongPress");
    await press(byLabel(root, "Mở toàn trang")[0]!);
    expect(open).toHaveBeenCalledWith("it-149", "b-erp");
  });
});

describe("BoardScreen writes", () => {
  it("moves a card with the status picker: it changes lane at once and the producer is called", async () => {
    const fake = createFakeWork();
    const { root } = await board(fake);
    await press(byLabel(root, "Đổi trạng thái ERP-149")[0]!);
    expect(allText(root)).toContain("Trạng thái");
    await pressLabel(root, "Chờ duyệt", true);
    expect(fake.calls).toContain("status it-149 st-review");
    expect(byLabel(root, "Chờ duyệt, 2").length).toBeGreaterThan(0);
    expect(allText(root)).toContain("Đã đổi trạng thái");
  });

  it("puts the card back and offers Retry when the move fails, then retries", async () => {
    const fake = createFakeWork();
    const { root } = await board(fake);
    fake.failNext("status", "server");
    await press(byLabel(root, "Đổi trạng thái ERP-149")[0]!);
    await pressLabel(root, "Chờ duyệt", true);
    expect(allText(root)).toContain("Không lưu được");
    expect(byLabel(root, "Đang làm, 3").length).toBeGreaterThan(0);
    await press(byLabel(root, "Thử lại")[0]!);
    expect(fake.calls).toContain("status it-149 st-review");
    expect(allText(root)).not.toContain("Không lưu được");
  });

  it("says the card changed elsewhere on a version conflict", async () => {
    const fake = createFakeWork();
    const { root } = await board(fake);
    fake.failNext("status", "conflict");
    await press(byLabel(root, "Đổi trạng thái ERP-149")[0]!);
    await pressLabel(root, "Chờ duyệt", true);
    expect(allText(root)).toContain("Đã đổi ở nơi khác — tải lại");
    await press(byLabel(root, "Tải lại")[0]!);
    expect(allText(root)).not.toContain("Đã đổi ở nơi khác");
  });

  it("Xong moves the card to the Done status", async () => {
    const fake = createFakeWork();
    const { root } = await board(fake);
    const row = byLabel(root, IT149).find(
      (n) => typeof n.props.onAccessibilityAction === "function",
    )!;
    await act2(() =>
      (row.props.onAccessibilityAction as (e: unknown) => void)({
        nativeEvent: { actionName: "done" },
      }),
    );
    expect(fake.calls).toContain("status it-149 st-done");
  });

  it("changes the due date from the menu and says so", async () => {
    const fake = createFakeWork();
    const { root } = await board(fake, { initialView: "kanban" });
    await press(card(root, IT149), "onLongPress");
    await press(byLabel(root, "Đổi hạn…")[0]!);
    await pressLabel(root, "Ngày mai");
    await pressLabel(root, "Xong");
    expect(fake.calls.some((c) => c.startsWith("due it-149 "))).toBe(true);
    expect(allText(root)).toContain("Đã đổi hạn");
  });

  it("hoãn moves the due day on, and a refused write puts the old day back", async () => {
    const fake = createFakeWork();
    const { root } = await board(fake);
    fake.failNext("due", "server");
    const row = byLabel(root, IT149).find(
      (n) => typeof n.props.onAccessibilityAction === "function",
    )!;
    await act2(() =>
      (row.props.onAccessibilityAction as (e: unknown) => void)({
        nativeEvent: { actionName: "snooze" },
      }),
    );
    expect(allText(root)).toContain("Không lưu được");
    expect(byLabel(root, IT149).length).toBeGreaterThan(0);
  });

  it("assigns people from the menu", async () => {
    const fake = createFakeWork();
    const { root } = await board(fake, { initialView: "kanban" });
    await press(card(root, IT149), "onLongPress");
    await press(byLabel(root, "Giao cho…")[0]!);
    await pressLabel(root, "Trần Minh Quân", true);
    await pressLabel(root, "Xong");
    expect(fake.calls.some((c) => c.startsWith("assignees it-149 "))).toBe(
      true,
    );
    expect(allText(root)).toContain("Đã đổi người phụ trách");
  });
});

describe("BoardScreen calendar", () => {
  it("draws the month, marks the days that have items due, and lists the selected day", async () => {
    const { root } = await board(createFakeWork(), { initialView: "calendar" });
    expect(allText(root)).toContain("Tháng 10, 2026");
    for (const head of ["T2", "T3", "CN"])
      expect(allText(root)).toContain(head);
    expect(allText(root)).toContain("Thứ Hai, 12/10");
    expect(allText(root)).toContain("Kiểm thử phân hệ công nợ");
    expect(byLabel(root, "9/10/2026, 1 việc").length).toBeGreaterThan(0);
  });

  it("selects another day and shows its items, or says it has none", async () => {
    const { root } = await board(createFakeWork(), { initialView: "calendar" });
    await press(byLabel(root, "15/10/2026, 1 việc")[0]!);
    expect(allText(root)).toContain("Thứ Năm, 15/10");
    expect(allText(root)).toContain("Tối ưu truy vấn báo cáo");
    await press(byLabel(root, "13/10/2026")[0]!);
    expect(allText(root)).toContain("Không có việc nào đến hạn trong ngày này");
  });

  it("changes month", async () => {
    const { root } = await board(createFakeWork(), { initialView: "calendar" });
    await press(byLabel(root, "Tháng sau")[0]!);
    expect(allText(root)).toContain("Tháng 11, 2026");
    await press(byLabel(root, "Tháng trước")[0]!);
    await press(byLabel(root, "Tháng trước")[0]!);
    expect(allText(root)).toContain("Tháng 9, 2026");
  });

  it("switches view and back keeps the board", async () => {
    const { root } = await board();
    await press(byLabel(root, "Lịch")[0]!);
    expect(allText(root)).toContain("Tháng 10, 2026");
    await press(byLabel(root, "Danh sách")[0]!);
    expect(allText(root)).toContain("Đang làm");
  });
});

describe("BoardScreen options, members and share", () => {
  it("opens Board-Options-Sheet with its switches and rows", async () => {
    const { root } = await board();
    await press(byLabel(root, "Tuỳ chọn board")[0]!);
    for (const label of [
      "Hiện việc đã hoàn thành",
      "Sao chép liên kết",
      "Chia sẻ…",
      "Thiết lập board, Mở trên web",
      "Tự động hoá, Mở trên web",
    ])
      expect(byLabel(root, label).length).toBeGreaterThan(0);
    expect(byLabel(root, "Thành viên, 4")).toHaveLength(1);
    expect(allText(root)).toContain("Công nghệ · Danh sách · 9 việc");
  });

  it("shows done items when the switch is on, and sorts by due date when asked", async () => {
    const { root } = await board();
    await press(byLabel(root, "Tuỳ chọn board")[0]!);
    const toggle = byRole(root, "switch")[0]!;
    expect(toggle.props.accessibilityState).toEqual({ checked: false });
    await press(toggle);
    expect(byRole(root, "switch")[0]!.props.accessibilityState).toEqual({
      checked: true,
    });
    expect(allText(root)).toContain("Khảo sát quy trình mua hàng");
    await press(byLabel(root, "Sắp xếp theo, Thứ tự trong cột")[0]!);
    expect(byLabel(root, "Sắp xếp theo, Hạn chót")).toHaveLength(1);
  });

  it("copies the board link and opens setup and automation on the web", async () => {
    const { root } = await board();
    await press(byLabel(root, "Tuỳ chọn board")[0]!);
    await press(byLabel(root, "Sao chép liên kết")[0]!);
    expect(copyBoard).toHaveBeenCalledWith("b-erp");
    await press(byLabel(root, "Tuỳ chọn board")[0]!);
    await press(byLabel(root, "Thiết lập board, Mở trên web")[0]!);
    expect(web).toHaveBeenCalledWith("settings", "b-erp");
    await press(byLabel(root, "Tuỳ chọn board")[0]!);
    await press(byLabel(root, "Tự động hoá, Mở trên web")[0]!);
    expect(web).toHaveBeenCalledWith("automation", "b-erp");
  });

  it("lists the board members", async () => {
    const { root } = await board();
    await press(byLabel(root, "Tuỳ chọn board")[0]!);
    await press(byLabel(root, "Thành viên, 4")[0]!);
    expect(allText(root)).toContain("Thành viên · 4");
    expect(byLabel(root, "Trần Minh Quân, Chủ board")).toHaveLength(1);
    expect(byLabel(root, "Lê Hoàng Phúc, Chỉnh sửa")).toHaveLength(1);
  });

  const openShare = async (fake: FakeWork) => {
    const view = await board(fake);
    await press(byLabel(view.root, "Tuỳ chọn board")[0]!);
    await press(byLabel(view.root, "Chia sẻ…")[0]!);
    return view;
  };

  it("reads who can open the board, with levels, guests and the visibility line", async () => {
    const { root } = await openShare(createFakeWork());
    const text = allText(root);
    expect(text).toContain("Mọi người trong Space Công nghệ mở được");
    expect(text).toContain("4 người · 1 khách");
    expect(byLabel(root, "Trần Minh Quân, Quản lý")).toHaveLength(1);
    expect(byLabel(root, "Nguyễn Thu Hà, Bạn, Chỉnh sửa")).toHaveLength(1);
    expect(byLabel(root, "khach@abc.vn, Khách, Chỉ xem")).toHaveLength(1);
    await press(byLabel(root, "Quản lý quyền trên web")[0]!);
    expect(web).toHaveBeenCalledWith("sharing", "b-erp");
  });

  it("reads a private board", async () => {
    const fake = createFakeWork();
    fake.setSharing("private");
    const { root } = await openShare(fake);
    expect(allText(root)).toContain(
      "Riêng tư — chỉ những người dưới đây mở được board",
    );
  });

  it("says plainly when the person may not see the sharing list", async () => {
    const fake = createFakeWork();
    fake.setSharing("forbidden");
    const { root } = await openShare(fake);
    expect(allText(root)).toContain("Bạn không xem được chia sẻ của board này");
    expect(byLabel(root, "Thử lại")).toHaveLength(0);
  });

  it("shows the failure with Retry and then the list", async () => {
    const fake = createFakeWork();
    fake.setSharing("error");
    const { root } = await openShare(fake);
    expect(allText(root)).toContain("Không tải được chia sẻ");
    fake.setSharing("workspace");
    await press(byLabel(root, "Thử lại").at(-1)!);
    expect(byLabel(root, "Trần Minh Quân, Quản lý")).toHaveLength(1);
  });
});

describe("BoardScreen quick add", () => {
  it("opens on this board and starts in the lane in view", async () => {
    const fake = createFakeWork();
    const { root } = await board(fake, { initialView: "kanban" });
    await press(byLabel(root, "Đang làm, 3")[0]!);
    await press(byLabel(root, "Thêm công việc")[0]!);
    expect(byLabel(root, "Triển khai ERP Q4").length).toBeGreaterThan(0);
    expect(byLabel(root, "Đang làm").length).toBeGreaterThan(0);
    const field = root.findAll(
      (n) =>
        typeof n.type === "string" &&
        typeof n.props.onChangeText === "function",
    )[0]!;
    await typeInto(field, "Gửi báo cáo đối chiếu công nợ");
    await press(byLabel(root, "Tạo việc")[0]!);
    expect(fake.calls).toContain("create Gửi báo cáo đối chiếu công nợ");
    expect(fake.calls.some((c) => /^status it-new-\d+ st-doing$/.test(c))).toBe(
      true,
    );
  });

  it("lets the status be picked in the sheet", async () => {
    const fake = createFakeWork();
    const { root } = await board(fake);
    await press(byLabel(root, "Thêm công việc")[0]!);
    await pressLabel(root, "Cần làm", true);
    await pressLabel(root, "Chờ duyệt", true);
    const field = root.findAll(
      (n) =>
        typeof n.type === "string" &&
        typeof n.props.onChangeText === "function",
    )[0]!;
    await typeInto(field, "Duyệt ngân sách");
    await press(byLabel(root, "Tạo việc")[0]!);
    expect(
      fake.calls.some((c) => /^status it-new-\d+ st-review$/.test(c)),
    ).toBe(true);
  });
});

describe("BoardScreen search and navigation", () => {
  it("goes back from the bar", async () => {
    back.mockClear();
    const { root } = await board();
    await press(byLabel(root, "Quay lại Công nghệ")[0]!);
    expect(back).toHaveBeenCalled();
  });

  it("opens the search field and filters the cards by it", async () => {
    const { root } = await board();
    await press(byLabel(root, "Tìm trong board")[0]!);
    const field = hosts(
      root,
      (p) => p.placeholder === "Tìm việc trong board",
    )[0]!;
    await typeInto(field, "công nợ");
    await new Promise((r) => setTimeout(r, 300));
    await flush();
    expect(allText(root)).toContain("Tối ưu truy vấn báo cáo công nợ");
    expect(allText(root)).not.toContain("Đồng bộ danh mục");
  });
});
