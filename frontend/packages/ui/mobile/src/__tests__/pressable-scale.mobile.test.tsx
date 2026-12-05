import React from "react";
import { act } from "react-test-renderer";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { IconButton } from "../components/icon-button";
import { PressableScale } from "../components/pressable-scale";
import { __setReducedMotion, __springs } from "./mocks";
import { render } from "./render";

const button = (root: ReturnType<typeof render>["root"]) =>
  root.findAll(
    (n) => typeof n.type === "string" && n.props.accessibilityRole === "button",
  )[0]!;

beforeEach(() => {
  __springs.length = 0;
  __setReducedMotion(false);
});

describe("PressableScale", () => {
  it("shrinks on press in and springs back on press out", () => {
    const { root } = render(
      <PressableScale accessibilityRole="button" scaleTo={0.88} />,
    );
    act(() => button(root).props.onPressIn({}));
    act(() => button(root).props.onPressOut({}));
    expect(__springs).toEqual([0.88, 1]);
  });

  it("still passes the press events through", () => {
    const onPressIn = vi.fn();
    const onPress = vi.fn();
    const { root } = render(
      <PressableScale
        accessibilityRole="button"
        onPressIn={onPressIn}
        onPress={onPress}
      />,
    );
    act(() => button(root).props.onPressIn({}));
    act(() => button(root).props.onPress());
    expect(onPressIn).toHaveBeenCalledTimes(1);
    expect(onPress).toHaveBeenCalledTimes(1);
  });

  it("does not animate under Reduce Motion, and the press still works", () => {
    __setReducedMotion(true);
    const onPress = vi.fn();
    const { root } = render(
      <PressableScale accessibilityRole="button" onPress={onPress} />,
    );
    act(() => button(root).props.onPressIn({}));
    act(() => button(root).props.onPressOut({}));
    act(() => button(root).props.onPress());
    expect(__springs).toEqual([]);
    expect(onPress).toHaveBeenCalledTimes(1);
  });

  it("an icon button scales to 0.88", () => {
    const { root } = render(
      <IconButton icon="Plus" accessibilityLabel="Thêm" />,
    );
    act(() => button(root).props.onPressIn({}));
    expect(__springs).toEqual([0.88]);
  });
});
