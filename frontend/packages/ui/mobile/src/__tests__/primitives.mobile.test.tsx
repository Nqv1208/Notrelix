import React from "react";
import { act } from "react-test-renderer";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { __announcements, __haptics } from "./mocks";
import {
  ActionSheet,
  Avatar,
  Badge,
  Banner,
  Button,
  Chip,
  ContextMenu,
  EmptyState,
  ErrorState,
  Fab,
  Icon,
  IconButton,
  LaneTabs,
  ListRow,
  Pill,
  PriorityIcon,
  SectionHeader,
  SegmentedControl,
  Sheet,
  Skeleton,
  StatusDot,
  Text,
  TextField,
  ToastProvider,
  badgeText,
  formSheetOptions,
  identityOf,
  initialsOf,
  useToast,
  ICON_NAMES,
  ICONS,
  themes,
} from "../index";
import {
  byLabel,
  byRole,
  hosts,
  press,
  render,
  styleOf,
  textOf,
} from "./render";

const lam = themes.lam;

beforeEach(() => {
  __haptics.length = 0;
  __announcements.length = 0;
});

describe("Text", () => {
  it("draws a token role in the theme colour and font", () => {
    const { root } = render(<Text variant="page-title">Xin chào</Text>);
    const [node] = hosts(root, (p) => p.children === "Xin chào");
    const style = styleOf(node!);
    expect(style.fontFamily).toBe("BeVietnamPro_600SemiBold");
    expect(style.fontSize).toBe(24);
    expect(style.color).toBe(lam.colors.text);
  });

  it("announces titles as headers and body as plain text", () => {
    const { root } = render(
      <>
        <Text variant="page-title">Tiêu đề</Text>
        <Text>Nội dung</Text>
      </>,
    );
    expect(byRole(root, "header")).toHaveLength(1);
  });

  it("scales body with Dynamic Type but caps dense roles at 1.3x", () => {
    const { root } = render(
      <>
        <Text variant="body">a</Text>
        <Text variant="metadata">b</Text>
      </>,
    );
    const [body] = hosts(root, (p) => p.children === "a");
    const [meta] = hosts(root, (p) => p.children === "b");
    expect(body!.props.maxFontSizeMultiplier).toBeUndefined();
    expect(meta!.props.maxFontSizeMultiplier).toBe(1.3);
  });

  it("takes its colour from the active theme", () => {
    const { root } = render(<Text tone="muted">x</Text>, "dem");
    expect(styleOf(hosts(root, (p) => p.children === "x")[0]!).color).toBe(
      themes.dem.colors.textMuted,
    );
  });
});

describe("Icon", () => {
  it("is hidden from screen readers unless labelled", () => {
    const { root } = render(
      <>
        <Icon name="Check" />
        <Icon name="Bell" accessibilityLabel="Thông báo" />
      </>,
    );
    expect(
      hosts(root, (p) => p.accessibilityElementsHidden === true),
    ).toHaveLength(1);
    expect(byLabel(root, "Thông báo")).toHaveLength(1);
  });

  it("covers the web curated set", () => {
    for (const name of [
      "Check",
      "ChevronRight",
      "Search",
      "Settings",
      "Inbox",
      "Trash2",
      "Loader2",
    ]) {
      expect(ICON_NAMES).toContain(name);
    }
    for (const name of ICON_NAMES) expect(ICONS[name], name).toBeDefined();
  });
});

describe("Button", () => {
  it("is a labelled button at least 44pt tall", () => {
    const onPress = vi.fn();
    const { root } = render(<Button title="Đăng nhập" onPress={onPress} />);
    const [button] = byRole(root, "button");
    expect(button!.props.accessibilityLabel).toBe("Đăng nhập");
    expect(styleOf(button!).minHeight).toBeGreaterThanOrEqual(44);
    press(button!);
    expect(onPress).toHaveBeenCalledOnce();
  });

  it("uses theme colours for each variant", () => {
    const colorOf = (variant: "primary" | "secondary" | "ghost" | "danger") =>
      styleOf(
        byRole(
          render(<Button title="x" variant={variant} />).root,
          "button",
        )[0]!,
      ).backgroundColor;
    expect(colorOf("primary")).toBe(lam.colors.accent);
    expect(colorOf("danger")).toBe(lam.colors.danger);
    expect(colorOf("secondary")).toBe(lam.colors.panel);
    expect(colorOf("ghost")).toBe("transparent");
  });

  it("is busy and not pressable while loading", () => {
    const { root } = render(<Button title="Gửi" loading />);
    const [button] = byRole(root, "button");
    expect(button!.props.accessibilityState).toEqual({
      disabled: true,
      busy: true,
    });
    expect(button!.props.disabled).toBe(true);
  });

  it("is dimmed and disabled when disabled", () => {
    const { root } = render(<Button title="Gửi" disabled />);
    const [button] = byRole(root, "button");
    expect(button!.props.accessibilityState).toEqual({
      disabled: true,
      busy: false,
    });
    expect(styleOf(button!).opacity).toBe(0.5);
  });

  it("can carry a hint and a different spoken label", () => {
    const { root } = render(
      <Button
        title="Xoá"
        accessibilityLabel="Xoá công việc"
        accessibilityHint="Không thể hoàn tác"
      />,
    );
    const [button] = byRole(root, "button");
    expect(button!.props.accessibilityLabel).toBe("Xoá công việc");
    expect(button!.props.accessibilityHint).toBe("Không thể hoàn tác");
  });
});

describe("IconButton", () => {
  it("is a 44pt labelled button", () => {
    const onPress = vi.fn();
    const { root } = render(
      <IconButton
        icon="Search"
        accessibilityLabel="Tìm kiếm"
        onPress={onPress}
      />,
    );
    const [button] = byRole(root, "button");
    expect(button!.props.accessibilityLabel).toBe("Tìm kiếm");
    expect(styleOf(button!).width).toBe(44);
    expect(styleOf(button!).height).toBe(44);
    press(button!);
    expect(onPress).toHaveBeenCalledOnce();
  });

  it("reports disabled", () => {
    const { root } = render(
      <IconButton icon="Search" accessibilityLabel="Tìm" disabled />,
    );
    expect(byRole(root, "button")[0]!.props.accessibilityState).toEqual({
      disabled: true,
    });
  });
});

describe("TextField", () => {
  it("names the input by its label and shows helper text", () => {
    const { root } = render(
      <TextField label="Email" helper="Dùng email công ty" value="" />,
    );
    const [input] = byLabel(root, "Email").filter((n) => n.type === "input");
    expect(input!.props.accessibilityHint).toBe("Dùng email công ty");
    expect(textOf(root.findAllByType("span")[1]!)).toBe("Dùng email công ty");
  });

  it("announces an error and marks the field invalid", () => {
    const { root } = render(
      <TextField label="Email" error="Email không hợp lệ" value="x" />,
    );
    const [input] = byLabel(root, "Email").filter((n) => n.type === "input");
    expect(input!.props["aria-invalid"]).toBe(true);
    expect(styleOf(input!).borderColor).toBe(lam.colors.danger);
    const [alert] = byRole(root, "alert");
    expect(textOf(alert!)).toBe("Email không hợp lệ");
  });

  it("highlights while focused and stops editing when disabled", () => {
    const { root } = render(<TextField label="Tên" value="" />);
    const find = () =>
      byLabel(root, "Tên").filter((n) => n.type === "input")[0]!;
    expect(styleOf(find()).borderColor).toBe(lam.colors.input);
    act(() => (find().props.onFocus as () => void)());
    expect(styleOf(find()).borderColor).toBe(lam.colors.ring);
    const disabled = render(<TextField label="Tên" disabled value="" />);
    const input = byLabel(disabled.root, "Tên").filter(
      (n) => n.type === "input",
    )[0]!;
    expect(input.props.editable).toBe(false);
  });
});

describe("ListRow", () => {
  it("is a button with title and subtitle in its label, 44pt or taller", () => {
    const onPress = vi.fn();
    const { root } = render(
      <ListRow
        title="Soạn báo cáo"
        subtitle="Hạn hôm nay"
        onPress={onPress}
        chevron
      />,
    );
    const [row] = byRole(root, "button");
    expect(row!.props.accessibilityLabel).toBe("Soạn báo cáo, Hạn hôm nay");
    expect(styleOf(row!).minHeight).toBeGreaterThanOrEqual(44);
    press(row!);
    expect(onPress).toHaveBeenCalledOnce();
  });

  it("reports selected and disabled, and has no role when inert", () => {
    const { root } = render(
      <>
        <ListRow title="A" selected onPress={() => {}} />
        <ListRow title="B" disabled onPress={() => {}} />
        <ListRow title="C" />
      </>,
    );
    const rows = byRole(root, "button");
    expect(rows).toHaveLength(2);
    expect(rows[0]!.props.accessibilityState).toEqual({
      disabled: false,
      selected: true,
    });
    expect(rows[1]!.props.accessibilityState).toEqual({
      disabled: true,
      selected: false,
    });
  });

  it("forwards long press and accessibility actions", () => {
    const onLongPress = vi.fn();
    const onAccessibilityAction = vi.fn();
    const { root } = render(
      <ListRow
        title="A"
        onLongPress={onLongPress}
        accessibilityActions={[{ name: "done", label: "Xong" }]}
        onAccessibilityAction={onAccessibilityAction}
      />,
    );
    const [row] = byRole(root, "button");
    press(row!, "onLongPress");
    expect(onLongPress).toHaveBeenCalledOnce();
    expect(row!.props.accessibilityActions).toEqual([
      { name: "done", label: "Xong" },
    ]);
  });
});

describe("SectionHeader", () => {
  it("is a header that speaks its count, with an optional action", () => {
    const onPress = vi.fn();
    const { root } = render(
      <SectionHeader
        title="Quá hạn"
        count={3}
        action={{ label: "Xem tất cả", onPress }}
      />,
    );
    const [header] = byRole(root, "header");
    expect(header!.props.accessibilityLabel).toBe("Quá hạn, 3");
    press(byLabel(root, "Xem tất cả")[0]!);
    expect(onPress).toHaveBeenCalledOnce();
  });
});

describe("Avatar", () => {
  it("shows initials and is named for screen readers", () => {
    const { root } = render(<Avatar name="Nguyễn Văn An" size={40} />);
    const [avatar] = byRole(root, "image");
    expect(avatar!.props.accessibilityLabel).toBe("Nguyễn Văn An");
    expect(textOf(avatar!)).toBe("NA");
    expect(styleOf(avatar!).width).toBe(40);
  });

  it("shows the image when there is one", () => {
    const { root } = render(<Avatar name="An" imageUri="https://x/y.png" />);
    expect(root.findAllByType("img")).toHaveLength(1);
    expect(root.findAllByType("span")).toHaveLength(0);
  });

  it("derives initials and a stable identity colour from the name", () => {
    expect(initialsOf("  linh  ")).toBe("L");
    expect(initialsOf("")).toBe("?");
    expect(initialsOf("Workspace 10")).toBe("W10");
    expect(identityOf("Linh")).toBe(identityOf("Linh"));
    const { root } = render(<Avatar name="Linh" />);
    expect(Object.values(lam.colors.identity).map((t) => t.fill)).toContain(
      styleOf(byRole(root, "image")[0]!).backgroundColor,
    );
  });
});

describe("Badge", () => {
  it("caps large counts and speaks the count with its label", () => {
    expect(badgeText(7, 99)).toBe("7");
    expect(badgeText(120, 99)).toBe("99+");
    const { root } = render(<Badge count={120} label="Hộp thư chưa đọc" />);
    expect(
      hosts(root, (p) => p.accessibilityLabel === "Hộp thư chưa đọc: 120"),
    ).toHaveLength(1);
    expect(textOf(root.children[0] as never)).toContain("99+");
  });

  it("renders nothing for zero", () => {
    const { root } = render(<Badge count={0} />);
    expect(hosts(root, () => true)).toHaveLength(0);
  });
});

describe("Chip", () => {
  it("reports selection and keeps a 44pt hit area", () => {
    const onPress = vi.fn();
    const { root } = render(
      <Chip label="Hôm nay" selected onPress={onPress} />,
    );
    const [chip] = byRole(root, "button");
    expect(chip!.props.accessibilityState).toEqual({
      selected: true,
      disabled: false,
    });
    const slop = chip!.props.hitSlop as { top: number; bottom: number };
    expect(
      (styleOf(chip!).height as number) + slop.top + slop.bottom,
    ).toBeGreaterThanOrEqual(44);
    expect(styleOf(chip!).borderColor).toBe(lam.colors.accent);
    press(chip!);
    expect(onPress).toHaveBeenCalledOnce();
  });

  it("is neutral when unselected and inert when disabled", () => {
    const { root } = render(<Chip label="Quá hạn" disabled />);
    const [chip] = byRole(root, "button");
    expect(chip!.props.accessibilityState).toEqual({
      selected: false,
      disabled: true,
    });
    expect(styleOf(chip!).opacity).toBe(0.5);
  });
});

describe("Pill, StatusDot, PriorityIcon", () => {
  it("Pill draws a labelled status in tone colours", () => {
    const { root } = render(<Pill label="Hoàn thành" tone="success" />);
    const [pill] = byLabel(root, "Hoàn thành");
    expect(styleOf(pill!).backgroundColor).toBe(lam.colors.successSoft);
  });

  it("StatusDot is decorative unless labelled and uses the work-status fill", () => {
    const { root } = render(
      <>
        <StatusDot status="doing" />
        <StatusDot status="done" accessibilityLabel="Hoàn thành" />
      </>,
    );
    const dots = hosts(root, (p) => "importantForAccessibility" in p);
    expect(dots[0]!.props.importantForAccessibility).toBe("no");
    expect(styleOf(dots[0]!).backgroundColor).toBe(
      lam.colors.workStatus.doing.fill,
    );
    expect(dots[1]!.props.accessibilityLabel).toBe("Hoàn thành");
  });

  it("PriorityIcon names its level in Vietnamese and can be relabelled", () => {
    const { root } = render(
      <>
        <PriorityIcon priority="urgent" />
        <PriorityIcon
          priority="low"
          labels={{ urgent: "U", high: "H", medium: "M", low: "Low" }}
        />
      </>,
    );
    expect(byLabel(root, "Ưu tiên khẩn cấp")).toHaveLength(1);
    expect(byLabel(root, "Ưu tiên low")).toHaveLength(1);
  });
});

describe("SegmentedControl", () => {
  const options = [
    { value: "list", label: "Danh sách" },
    { value: "kanban", label: "Kanban" },
  ] as const;

  it("is a tablist whose selected tab is reported, and changes on press", () => {
    const onChange = vi.fn();
    const { root } = render(
      <SegmentedControl
        options={options}
        value="list"
        onChange={onChange}
        accessibilityLabel="Chế độ xem"
      />,
    );
    expect(byRole(root, "tablist")[0]!.props.accessibilityLabel).toBe(
      "Chế độ xem",
    );
    const [list, kanban] = byRole(root, "tab");
    expect(list!.props.accessibilityState).toEqual({ selected: true });
    expect(styleOf(list!).minHeight).toBeGreaterThanOrEqual(40);
    press(list!);
    expect(onChange).not.toHaveBeenCalled();
    press(kanban!);
    expect(onChange).toHaveBeenCalledWith("kanban");
  });
});

describe("LaneTabs", () => {
  it("lists status lanes with counts and selects one", () => {
    const onChange = vi.fn();
    const { root } = render(
      <LaneTabs
        accessibilityLabel="Cột trạng thái"
        activeKey="todo"
        onChange={onChange}
        lanes={[
          { key: "todo", label: "Cần làm", count: 4, status: "todo" },
          { key: "done", label: "Xong", count: 9, status: "done" },
        ]}
      />,
    );
    expect(byRole(root, "tablist")[0]!.props.accessibilityLabel).toBe(
      "Cột trạng thái",
    );
    const [todo, done] = byRole(root, "tab");
    expect(todo!.props.accessibilityLabel).toBe("Cần làm, 4");
    expect(todo!.props.accessibilityState).toEqual({ selected: true });
    expect(styleOf(todo!).minHeight).toBeGreaterThanOrEqual(44);
    press(done!);
    expect(onChange).toHaveBeenCalledWith("done");
  });
});

describe("Sheet and ActionSheet", () => {
  it("renders nothing while hidden and closes from the scrim", () => {
    const onClose = vi.fn();
    const hidden = render(
      <Sheet visible={false} onClose={onClose} title="T">
        <Text>body</Text>
      </Sheet>,
    );
    expect(hosts(hidden.root, () => true)).toHaveLength(0);
    const shown = render(
      <Sheet visible onClose={onClose} title="Giao cho">
        <Text>body</Text>
      </Sheet>,
    );
    expect(byRole(shown.root, "header")).toHaveLength(1);
    expect(
      hosts(shown.root, (p) => p.accessibilityViewIsModal === true),
    ).toHaveLength(1);
    press(byLabel(shown.root, "Đóng")[0]!);
    expect(onClose).toHaveBeenCalledOnce();
  });

  it("offers formSheet route options", () => {
    expect(formSheetOptions()).toMatchObject({
      presentation: "formSheet",
      sheetAllowedDetents: [0.5, 1],
    });
  });

  it("closes then runs the chosen action, with a cancel row", () => {
    const onClose = vi.fn();
    const onPress = vi.fn();
    const onDelete = vi.fn();
    const { root } = render(
      <ActionSheet
        visible
        onClose={onClose}
        title="Thao tác khác"
        actions={[
          { key: "assign", label: "Giao cho…", icon: "User", onPress },
          { key: "delete", label: "Xoá", destructive: true, onPress: onDelete },
          { key: "off", label: "Tắt", disabled: true, onPress: () => {} },
        ]}
      />,
    );
    press(byLabel(root, "Giao cho…")[0]!);
    expect(onClose).toHaveBeenCalledOnce();
    expect(onPress).toHaveBeenCalledOnce();
    expect(byLabel(root, "Tắt")[0]!.props.accessibilityState).toEqual({
      disabled: true,
    });
    expect(byLabel(root, "Huỷ")).toHaveLength(2); // scrim + cancel row
  });
});

describe("ContextMenu", () => {
  it("opens on long press with a haptic and mirrors the actions for screen readers", () => {
    const onPress = vi.fn();
    const actions = [{ key: "done", label: "Đánh dấu xong", onPress }];
    const { root } = render(
      <ContextMenu title="Thao tác khác cho Soạn báo cáo" actions={actions}>
        {(open, a11y) => (
          <ListRow title="Soạn báo cáo" onLongPress={open} {...a11y} />
        )}
      </ContextMenu>,
    );
    const [row] = byRole(root, "button");
    expect(row!.props.accessibilityActions).toEqual([
      { name: "done", label: "Đánh dấu xong" },
    ]);
    act(() =>
      (row!.props.onAccessibilityAction as (e: unknown) => void)({
        nativeEvent: { actionName: "done" },
      }),
    );
    expect(onPress).toHaveBeenCalledOnce();
    expect(
      hosts(root, (p) => p.accessibilityViewIsModal === true),
    ).toHaveLength(0);
    press(row!, "onLongPress");
    expect(__haptics).toContain("impact:medium");
    expect(
      hosts(root, (p) => p.accessibilityViewIsModal === true),
    ).toHaveLength(1);
  });
});

describe("EmptyState and ErrorState", () => {
  it("EmptyState shows a title, a description and one action", () => {
    const onPress = vi.fn();
    const { root } = render(
      <EmptyState
        title="Chưa có việc"
        description="Thêm việc đầu tiên"
        action={{ label: "Thêm công việc", onPress }}
      />,
    );
    expect(byRole(root, "header")).toHaveLength(1);
    expect(byRole(root, "button")).toHaveLength(1);
    press(byRole(root, "button")[0]!);
    expect(onPress).toHaveBeenCalledOnce();
  });

  it("EmptyState is text and one action only: no icon tile", () => {
    const { root } = render(
      <EmptyState title="Chưa có việc" description="Thêm việc đầu tiên" />,
    );
    const square = root.findAll(
      (n) =>
        typeof n.type === "string" &&
        styleOf(n).width === 56 &&
        styleOf(n).height === 56,
    );
    expect(square).toHaveLength(0);
    expect(
      root.findAll((n) => typeof n.type === "string" && n.type === "svg"),
    ).toHaveLength(0);
  });

  it("ErrorState is an alert with a retry", () => {
    const onRetry = vi.fn();
    const { root } = render(
      <ErrorState title="Không tải được" onRetry={onRetry} />,
    );
    expect(byRole(root, "alert")).toHaveLength(1);
    const [retry] = byLabel(root, "Thử lại");
    press(retry!);
    expect(onRetry).toHaveBeenCalledOnce();
  });

  it("ErrorState without a handler has no retry button", () => {
    const { root } = render(<ErrorState title="Không có quyền" />);
    expect(byRole(root, "button")).toHaveLength(0);
  });
});

describe("Skeleton", () => {
  it("is hidden from screen readers and takes its size", () => {
    const { root } = render(<Skeleton width={120} height={20} />);
    const [node] = hosts(root, (p) => p.accessibilityElementsHidden === true);
    expect(styleOf(node!).width).toBe(120);
    expect(styleOf(node!).height).toBe(20);
    expect(styleOf(node!).backgroundColor).toBe(lam.colors.hoverStrong);
  });
});

describe("Toast", () => {
  function Trigger({
    options,
  }: {
    options: Parameters<ReturnType<typeof useToast>["show"]>[0];
  }) {
    const toast = useToast();
    return <Button title="show" onPress={() => toast.show(options)} />;
  }

  it("announces, shows, then dismisses itself", () => {
    vi.useFakeTimers();
    const { root } = render(
      <ToastProvider>
        <Trigger options={{ message: "Đã đánh dấu xong" }} />
      </ToastProvider>,
    );
    expect(byLabel(root, "Đã đánh dấu xong")).toHaveLength(0);
    press(byLabel(root, "show")[0]!);
    expect(textOf(root as never)).toContain("Đã đánh dấu xong");
    expect(__announcements).toEqual(["Đã đánh dấu xong"]);
    act(() => {
      vi.advanceTimersByTime(4100);
    });
    expect(textOf(root as never)).not.toContain("Đã đánh dấu xong");
    vi.useRealTimers();
  });

  it("runs its action and dismisses; errors are alerts", () => {
    const onAction = vi.fn();
    const { root } = render(
      <ToastProvider>
        <Trigger
          options={{
            message: "Lỗi",
            tone: "danger",
            action: { label: "Hoàn tác", onPress: onAction },
          }}
        />
      </ToastProvider>,
    );
    press(byLabel(root, "show")[0]!);
    expect(
      hosts(root, (p) => p.accessibilityRole === "alert").length,
    ).toBeGreaterThan(0);
    press(byLabel(root, "Hoàn tác")[0]!);
    expect(onAction).toHaveBeenCalledOnce();
    expect(textOf(root as never)).not.toContain("Lỗi");
  });
});

describe("Banner and Fab", () => {
  it("Banner is a live alert with an optional action", () => {
    const onPress = vi.fn();
    const { root } = render(
      <Banner
        tone="offline"
        message="Mất kết nối"
        action={{ label: "Thử lại", onPress }}
      />,
    );
    const [banner] = byRole(root, "alert");
    expect(banner!.props.accessibilityLiveRegion).toBe("polite");
    expect(styleOf(banner!).backgroundColor).toBe(lam.colors.inverse);
    expect(textOf(banner!)).toContain("Mất kết nối");
    press(byLabel(root, "Thử lại")[0]!);
    expect(onPress).toHaveBeenCalledOnce();
  });

  it("Fab is a labelled 56pt button", () => {
    const onPress = vi.fn();
    const { root } = render(<Fab label="Thêm công việc" onPress={onPress} />);
    const [fab] = byRole(root, "button");
    expect(fab!.props.accessibilityLabel).toBe("Thêm công việc");
    expect(styleOf(fab!).height).toBe(56);
    press(fab!);
    expect(onPress).toHaveBeenCalledOnce();
  });
});
