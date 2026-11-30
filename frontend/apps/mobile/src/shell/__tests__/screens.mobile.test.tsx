import React from "react";
import { describe, expect, it, vi } from "vitest";
import {
  WorkspaceDrawerView,
  type WorkspaceDrawerViewProps,
} from "../workspace-drawer-view";
import { RootHeaderView } from "../root-header";
import { SearchView, type SearchViewProps } from "../screens/search-screen";
import { AppearanceView } from "../screens/appearance-screen";
import { OfflineBanner, clockText, isOffline } from "../offline-banner";
import {
  byLabel,
  byRole,
  press,
  render,
  styleOf,
  textOf,
  type Node,
} from "./render";
import { buildTheme } from "@notrelix/ui-mobile";

vi.mock("expo-router", () => ({
  useRouter: () => ({ push: vi.fn(), back: vi.fn(), navigate: vi.fn() }),
}));
vi.mock("@react-native-community/netinfo", () => ({
  default: { addEventListener: () => () => {} },
}));

const workspaces = [
  { id: "a", name: "Minh An Group", memberCount: 128 },
  { id: "b", name: "Minh An Retail", memberCount: 40 },
  { id: "c", name: "Công ty Bình Phát", memberCount: 9 },
];
const summary = {
  total: 8,
  perWorkspace: [
    { workspaceId: "a", unread: 5, hasMention: false },
    { workspaceId: "b", unread: 2, hasMention: false },
    { workspaceId: "c", unread: 1, hasMention: true },
  ],
};

function drawer(over: Partial<WorkspaceDrawerViewProps> = {}) {
  const handlers = {
    onSelectAll: vi.fn(),
    onSelectWorkspace: vi.fn(),
    onAddWorkspace: vi.fn(),
    onHome: vi.fn(),
    onInbox: vi.fn(),
    onSpace: vi.fn(),
    onInvite: vi.fn(),
    onAccount: vi.fn(),
    onSharedInbox: vi.fn(),
  };
  const ui = render(
    <WorkspaceDrawerView
      workspaces={workspaces}
      activeId="a"
      mode="workspace"
      summary={summary}
      attention={{}}
      spaces={[
        { id: "s1", name: "Kế toán" },
        { id: "s2", name: "Nhân sự" },
      ]}
      role="admin"
      userName="Nguyễn Thu Hà"
      currentTab="index"
      {...handlers}
      {...over}
    />,
  );
  return { ...ui, ...handlers };
}

const all = (root: Node) => textOf(root as never);

describe("workspace drawer", () => {
  it("is a modal view whose rail names every workspace with its unread and mention", () => {
    const { root } = drawer();
    expect(
      root.findAll((n) => n.props.accessibilityViewIsModal === true).length,
    ).toBeGreaterThan(0);
    expect(byLabel(root, "Tất cả workspace, 8 chưa đọc")).toHaveLength(1);
    expect(byLabel(root, "Minh An Group, 5 chưa đọc")).toHaveLength(1);
    expect(
      byLabel(root, "Công ty Bình Phát, 1 chưa đọc, có người nhắc đến bạn"),
    ).toHaveLength(1);
    expect(byLabel(root, "Thêm workspace")).toHaveLength(1);
  });

  it("marks only the selected workspace and shows its panel", () => {
    const { root } = drawer();
    const selected = root.findAll(
      (n) =>
        typeof n.type === "string" &&
        n.props.accessibilityState?.selected === true,
    );
    expect(selected.map((n) => n.props.accessibilityLabel)).toContain(
      "Minh An Group, 5 chưa đọc",
    );
    const text = all(root);
    expect(text).toContain("128 thành viên · Quản trị viên");
    expect(text).toContain("Kế toán");
    expect(text).toContain("Tất cả Space");
    expect(text).toContain("Mời thành viên");
  });

  it("goes where each row says", async () => {
    const ui = drawer();
    await press(byLabel(ui.root, "Minh An Retail, 2 chưa đọc")[0]!);
    expect(ui.onSelectWorkspace).toHaveBeenCalledWith("b");
    await press(byLabel(ui.root, "Tất cả workspace, 8 chưa đọc")[0]!);
    expect(ui.onSelectAll).toHaveBeenCalled();
    await press(byLabel(ui.root, "Kế toán")[0]!);
    expect(ui.onSpace).toHaveBeenCalledWith("s1");
    await press(byLabel(ui.root, "Tất cả Space")[0]!);
    expect(ui.onSpace).toHaveBeenCalledWith(null);
    await press(byLabel(ui.root, "Tài khoản, Nguyễn Thu Hà")[0]!);
    expect(ui.onAccount).toHaveBeenCalled();
    await press(byLabel(ui.root, "Hộp thư, 5")[0]!);
    expect(ui.onInbox).toHaveBeenCalled();
  });

  it("shows one summary row per workspace under 'Tất cả workspace'", async () => {
    const ui = drawer({
      mode: "all",
      attention: {
        a: { overdue: 1, today: 3, approvals: 0, mentionedBy: null },
        b: { overdue: 0, today: 0, approvals: 1, mentionedBy: null },
        c: { overdue: 0, today: 0, approvals: 0, mentionedBy: "Lê Văn Bình" },
      },
    });
    const text = all(ui.root);
    expect(text).toContain("Việc cần bạn ở mọi workspace");
    expect(text).toContain("3 việc hôm nay · 1 quá hạn");
    expect(text).toContain("1 việc chờ bạn duyệt");
    expect(text).toContain("Lê Văn Bình nhắc đến bạn");
    await press(byLabel(ui.root, "Mở Hộp thư chung")[0]!);
    expect(ui.onSharedInbox).toHaveBeenCalled();
  });
});

describe("root header", () => {
  it("names the workspace, opens the drawer and the search", async () => {
    const onOpenDrawer = vi.fn();
    const onSearch = vi.fn();
    const { root } = render(
      <RootHeaderView
        workspaceId="a"
        workspaceName="Minh An Group"
        otherHasNew
        onOpenDrawer={onOpenDrawer}
        onSearch={onSearch}
      />,
    );
    const tile = byLabel(root, "Workspace Minh An Group, đổi workspace")[0]!;
    expect(tile.props.accessibilityHint).toBe("Có mục mới ở workspace khác");
    await press(tile);
    await press(byLabel(root, "Tìm kiếm")[0]!);
    expect(onOpenDrawer).toHaveBeenCalled();
    expect(onSearch).toHaveBeenCalled();
  });
});

function search(props: Partial<SearchViewProps> = {}) {
  const handlers = {
    onChangeText: vi.fn(),
    onSubmit: vi.fn(),
    onCancel: vi.fn(),
    onPickRecent: vi.fn(),
    onClearRecent: vi.fn(),
    onOpen: vi.fn(),
    onRetry: vi.fn(),
  };
  const ui = render(
    <SearchView
      text=""
      state={{ kind: "idle" }}
      recent={[]}
      {...handlers}
      {...props}
    />,
  );
  return { ...ui, ...handlers };
}

const hits = {
  work: [
    {
      id: "i1",
      kind: "work" as const,
      title: "Đối chiếu sao kê",
      subtitle: "KT-27 · Đóng sổ",
      boardId: "b1",
    },
  ],
  docs: [
    {
      id: "d1",
      kind: "doc" as const,
      title: "Hướng dẫn đối chiếu",
      subtitle: "Kế toán",
    },
  ],
  boards: [],
};

describe("search screen states", () => {
  it("idle with history: recent searches that fill the field again and can be cleared", async () => {
    const ui = search({ recent: ["đối chiếu công nợ", "ERP-142"] });
    expect(all(ui.root)).toContain("Tìm gần đây");
    await press(byLabel(ui.root, "Tìm lại ERP-142")[0]!);
    expect(ui.onPickRecent).toHaveBeenCalledWith("ERP-142");
    await press(byLabel(ui.root, "Xoá lịch sử tìm kiếm")[0]!);
    expect(ui.onClearRecent).toHaveBeenCalled();
  });

  it("idle without history: asks for two characters", () => {
    expect(all(search().root)).toContain("Gõ ít nhất 2 ký tự.");
  });

  it("loading: skeleton rows, no results text", () => {
    const ui = search({ text: "đối", state: { kind: "loading" } });
    expect(byLabel(ui.root, "Đang tìm")).toHaveLength(1);
  });

  it("error: says so and retries", async () => {
    const ui = search({ text: "đối", state: { kind: "error" } });
    expect(all(ui.root)).toContain("Không tìm được lúc này");
    await press(byLabel(ui.root, "Thử lại")[0]!);
    expect(ui.onRetry).toHaveBeenCalled();
  });

  it("empty: names what was searched", () => {
    const ui = search({
      text: "zzz",
      state: { kind: "results", results: { work: [], docs: [], boards: [] } },
    });
    expect(all(ui.root)).toContain("Không có kết quả cho “zzz”");
  });

  it("results: sections with counts, filters narrow them, a hit opens", async () => {
    const ui = search({
      text: "đối chiếu",
      state: { kind: "results", results: hits },
    });
    expect(all(ui.root)).toContain("Công việc");
    expect(all(ui.root)).toContain("Trang");
    expect(byLabel(ui.root, "Công việc 1")).toHaveLength(1);
    await press(byLabel(ui.root, "Hướng dẫn đối chiếu, Kế toán")[0]!);
    expect(ui.onOpen).toHaveBeenCalledWith(hits.docs[0]);

    await press(byLabel(ui.root, "Trang 1")[0]!);
    expect(byLabel(ui.root, "Đối chiếu sao kê, KT-27 · Đóng sổ")).toHaveLength(
      0,
    );
  });

  it("typing and cancelling reach the owner", async () => {
    const ui = search({ text: "a" });
    const field = ui.root.findAll((n) => n.type === "input")[0]!;
    await (async () =>
      (field.props.onChangeText as (t: string) => void)("ab"))();
    expect(ui.onChangeText).toHaveBeenCalledWith("ab");
    await press(byLabel(ui.root, "Huỷ")[0]!);
    expect(ui.onCancel).toHaveBeenCalled();
  });
});

describe("appearance screen", () => {
  it("lists the five colour sets as radios and picks one", async () => {
    const onChange = vi.fn();
    const { root } = render(
      <AppearanceView
        state={{ theme: "lam", useCompanyDefault: false }}
        onChange={onChange}
        onBack={() => {}}
      />,
    );
    const radios = byRole(root, "radio");
    expect(radios).toHaveLength(5);
    expect(
      radios.filter((r) => r.props.accessibilityState.selected),
    ).toHaveLength(1);
    await press(radios[3]!);
    expect(onChange).toHaveBeenCalledWith({ kind: "pick", theme: "dem" });
  });

  it("shows Lam as the set in use under the company default, and the toggle turns it off", async () => {
    const onChange = vi.fn();
    const { root } = render(
      <AppearanceView
        state={{ theme: "system", useCompanyDefault: true }}
        onChange={onChange}
        onBack={() => {}}
      />,
    );
    const selected = byRole(root, "radio").filter(
      (r) => r.props.accessibilityState.selected,
    );
    expect(selected).toHaveLength(1);
    expect(selected[0]!.props.accessibilityLabel).toContain("Lam Notrelix");
    const company = byLabel(root, "Theo bộ mặc định của công ty")[0]!;
    expect(company.props.accessibilityState.checked).toBe(true);
    await press(company);
    expect(onChange).toHaveBeenCalledWith({
      kind: "company-default",
      on: false,
    });
  });

  it("draws the colour-set group as a raised, outlined card so it reads against the dark canvas", () => {
    const dark = buildTheme("dem").colors;
    const { root } = render(
      <AppearanceView
        state={{ theme: "dem", useCompanyDefault: false }}
        onChange={() => {}}
        onBack={() => {}}
      />,
      "dem",
    );
    let card: Node | null = byRole(root, "radio")[0]!;
    while (card && styleOf(card).overflow !== "hidden") card = card.parent;
    expect(card).not.toBeNull();
    expect(styleOf(card!).backgroundColor).toBe(dark.raised);
    expect(styleOf(card!).borderColor).toBe(dark.line);
    expect(styleOf(card!).borderWidth).toBe(1);
  });

  it("turns system theme on and off", async () => {
    const onChange = vi.fn();
    const { root } = render(
      <AppearanceView
        state={{ theme: "dem", useCompanyDefault: false }}
        onChange={onChange}
        onBack={() => {}}
      />,
    );
    await press(byLabel(root, "Theo hệ thống")[0]!);
    expect(onChange).toHaveBeenCalledWith({ kind: "follow-system", on: true });
  });
});

describe("offline banner", () => {
  it("says 'Mất kết nối' with the time of the saved copy, and only while offline", () => {
    const since = new Date(2026, 9, 12, 10, 6);
    const shown = render(<OfflineBanner since={since} />);
    expect(clockText(since)).toBe("10:06");
    expect(all(shown.root)).toContain("Mất kết nối");
    expect(all(shown.root)).toContain("Đang xem bản lưu lúc 10:06");
    expect(byRole(shown.root, "alert")).toHaveLength(1);
    expect(all(render(<OfflineBanner since={null} />).root)).toBe("");
  });

  it("counts only a clear 'no' as offline", () => {
    expect(isOffline({ isConnected: false, isInternetReachable: null })).toBe(
      true,
    );
    expect(isOffline({ isConnected: true, isInternetReachable: false })).toBe(
      true,
    );
    expect(isOffline({ isConnected: true, isInternetReachable: null })).toBe(
      false,
    );
  });
});
