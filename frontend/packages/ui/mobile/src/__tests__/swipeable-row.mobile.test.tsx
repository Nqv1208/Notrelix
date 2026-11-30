import React from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { __haptics, __lastSwipeable } from "./mocks";
import { ListRow, SwipeableRow, swipeAccessibility } from "../index";
import { byLabel, byRole, press, render } from "./render";

const done = {
  key: "done",
  label: "Xong",
  icon: "Check" as const,
  tone: "success" as const,
  confirms: true,
  onTrigger: vi.fn(),
};
const snooze = {
  key: "snooze",
  label: "Hoãn",
  tone: "warning" as const,
  onTrigger: vi.fn(),
};
const due = { key: "due", label: "Đổi hạn", onTrigger: vi.fn() };

const row = (props: Partial<React.ComponentProps<typeof SwipeableRow>> = {}) =>
  render(
    <SwipeableRow startActions={[done]} endActions={[snooze, due]} {...props}>
      <ListRow title="Soạn báo cáo" onPress={() => {}} />
    </SwipeableRow>,
  );

beforeEach(() => {
  vi.clearAllMocks();
  __haptics.length = 0;
});

describe("SwipeableRow", () => {
  it("exposes every swipe action as an accessibility action on the row", () => {
    const { root } = row();
    const [rowNode] = byRole(root, "button").filter(
      (n) => n.props.accessibilityActions,
    );
    expect(rowNode!.props.accessibilityActions).toEqual([
      { name: "done", label: "Xong" },
      { name: "snooze", label: "Hoãn" },
      { name: "due", label: "Đổi hạn" },
    ]);
    (rowNode!.props.onAccessibilityAction as (e: unknown) => void)({
      nativeEvent: { actionName: "snooze" },
    });
    expect(snooze.onTrigger).toHaveBeenCalledOnce();
  });

  it("builds the same actions with the helper", () => {
    const a11y = swipeAccessibility([done], [snooze]);
    expect(a11y.accessibilityActions.map((a) => a.name)).toEqual([
      "done",
      "snooze",
    ]);
  });

  it("reveals labelled action buttons on each side", () => {
    const { root } = row();
    expect(byLabel(root, "Xong").length).toBeGreaterThan(0);
    expect(byLabel(root, "Hoãn")).toHaveLength(1);
    expect(byLabel(root, "Đổi hạn")).toHaveLength(1);
  });

  it("runs a revealed action when tapped, with a success haptic for Xong", () => {
    const { root } = row();
    press(
      byRole(root, "button").filter(
        (n) => n.props.accessibilityLabel === "Xong",
      )[0]!,
    );
    expect(done.onTrigger).toHaveBeenCalledOnce();
    expect(__haptics).toContain("notification:success");
  });

  it("runs a single start action when the swipe right is released open", () => {
    row();
    (__lastSwipeable.props!.onSwipeableOpen as (d: string) => void)("right");
    expect(done.onTrigger).toHaveBeenCalledOnce();
  });

  it("only reveals, not runs, a side with several actions", () => {
    row();
    (__lastSwipeable.props!.onSwipeableOpen as (d: string) => void)("left");
    expect(snooze.onTrigger).not.toHaveBeenCalled();
    expect(due.onTrigger).not.toHaveBeenCalled();
  });

  it("is just the row when disabled or without actions", () => {
    __lastSwipeable.props = null;
    row({ disabled: true });
    expect(__lastSwipeable.props).toBeNull();
    render(
      <SwipeableRow>
        <ListRow title="x" />
      </SwipeableRow>,
    );
    expect(__lastSwipeable.props).toBeNull();
  });
});
