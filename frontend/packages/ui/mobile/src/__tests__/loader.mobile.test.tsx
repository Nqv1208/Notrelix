import React from "react";
import { beforeEach, describe, expect, it } from "vitest";
import { Button } from "../components/button";
import {
  IndeterminateBar,
  NotrelixLoader,
} from "../components/notrelix-loader";
import { TextField } from "../components/text-field";
import { themes } from "../theme/theme";
import { __setReducedMotion } from "./mocks";
import { render } from "./render";

const strokes = (root: ReturnType<typeof render>["root"]) =>
  root.findAll((n) => (n.type as unknown) === "animated-view");
const flat = (style: unknown): Record<string, unknown> =>
  Array.isArray(style)
    ? Object.assign({}, ...style.map(flat))
    : ((style as Record<string, unknown>) ?? {});

beforeEach(() => __setReducedMotion(false));

describe("NotrelixLoader", () => {
  it("is a progress indicator made of the logo's three strokes", () => {
    const { root } = render(<NotrelixLoader />);
    const bar = root.findAll(
      (n) => n.props.accessibilityRole === "progressbar",
    )[0]!;
    expect(bar.props.accessibilityLabel).toBe("Đang tải");
    expect(strokes(root)).toHaveLength(3);
    expect(root.findAll((n) => n.type === "path")).toHaveLength(3);
  });

  it("under Reduce Motion stays still and fully drawn", () => {
    __setReducedMotion(true);
    const { root } = render(<NotrelixLoader />);
    for (const stroke of strokes(root))
      expect(flat(stroke.props.style).opacity).toBe(1);
  });

  it("inside a primary button it draws in the on-accent colour", () => {
    const { root } = render(<NotrelixLoader tone="onAccent" width={29} />);
    const fills = root
      .findAll((n) => n.type === "path")
      .map((n) => n.props.fill);
    expect(new Set(fills)).toEqual(new Set([themes.lam.colors.onAccent]));
  });

  it("has a thin indeterminate bar on the accent-soft track", () => {
    const { root } = render(<IndeterminateBar width={120} />);
    const track = root.findAll((n) => n.type === "div")[0]!;
    expect(flat(track.props.style)).toMatchObject({
      width: 120,
      height: 3,
      backgroundColor: themes.lam.colors.accentSoft,
    });
  });
});

describe("Button busy state", () => {
  it("darkens, shows the loader and the busy title", () => {
    const { root } = render(
      <Button
        title="Đăng nhập"
        loadingTitle="Đang đăng nhập"
        size="lg"
        loading
      />,
    );
    const button = root.findAll(
      (n) => n.type === "button" && n.props.accessibilityRole === "button",
    )[0]!;
    expect(button.props.accessibilityState).toMatchObject({ busy: true });
    expect(flat(button.props.style).backgroundColor).toBe(
      themes.lam.colors.accentInk,
    );
    expect(
      root.findAll((n) => n.props.accessibilityRole === "progressbar"),
    ).not.toHaveLength(0);
    expect(
      JSON.stringify(
        root.findAll((n) => n.type === "span").map((n) => n.children),
      ),
    ).toContain("Đang đăng nhập");
  });
});

describe("TextField large", () => {
  it("is 52pt with a 14pt radius and stays on its panel while disabled", () => {
    const { root } = render(
      <TextField size="lg" label="Mật khẩu" disabled value="x" />,
    );
    const field = root.findAll((n) => n.type === "input")[0]!;
    const style = flat(field.props.style);
    expect(style).toMatchObject({
      minHeight: 52,
      borderRadius: 14,
      backgroundColor: themes.lam.colors.panel,
      color: themes.lam.colors.textMuted,
    });
  });
});
