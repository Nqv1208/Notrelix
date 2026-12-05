import React from "react";
import { act } from "react-test-renderer";
import { describe, expect, it, vi } from "vitest";
import { logoHex } from "@notrelix/ui-tokens";
import {
  BrandGlow,
  Button,
  CodeField,
  GLOW_OPACITY,
  NotrelixLogo,
  themes,
} from "../index";
import { byRole, hosts, render, styleOf } from "./render";

const stopsOf = (root: ReturnType<typeof render>["root"]) =>
  root.findAll((n) => n.type === "stop").map((n) => n.props);

describe("NotrelixLogo", () => {
  it("draws the three paths with the logo's gradient colours at 408:318", () => {
    const { root } = render(<NotrelixLogo width={72} />);
    expect(root.findAll((n) => n.type === "path")).toHaveLength(3);
    const [svg] = root.findAll((n) => n.type === "svg");
    expect(svg!.props.width).toBe(72);
    expect(svg!.props.height).toBe(56);
    expect(svg!.props.viewBox).toBe("0 0 408 318");
    const colors = stopsOf(root).map((s) => s.stopColor);
    expect(colors).toEqual(
      expect.arrayContaining([
        logoHex.red,
        logoHex.coral,
        logoHex.gold,
        logoHex.sage,
        logoHex.blue,
        logoHex.ember,
      ]),
    );
  });

  it("is decorative unless labelled, and gives each mark its own gradient ids", () => {
    const { root } = render(
      <>
        <NotrelixLogo />
        <NotrelixLogo accessibilityLabel="Notrelix" />
      </>,
    );
    const [plain, named] = root.findAll((n) => n.type === "svg");
    expect(plain!.props.importantForAccessibility).toBe("no-hide-descendants");
    expect(named!.props.accessibilityLabel).toBe("Notrelix");
    const ids = root
      .findAll((n) => (n.type as unknown) === "linear-gradient")
      .map((n) => n.props.id);
    expect(new Set(ids).size).toBe(6);
  });

  it("fills its parent at 100%", () => {
    const { root } = render(<NotrelixLogo width="100%" />);
    expect(root.findAll((n) => n.type === "svg")[0]!.props.width).toBe("100%");
  });
});

describe("BrandGlow", () => {
  const blooms = (id: Parameters<typeof render>[1]) =>
    render(<BrandGlow />, id).root.findAll(
      (n) => (n.type as unknown) === "radial-gradient",
    );

  it("blooms in the logo's red, coral and blue on the light themes", () => {
    for (const id of ["lam", "san-ho", "xo-thom"] as const) {
      const stops = stopsOf(render(<BrandGlow />, id).root);
      expect(stops.map((s) => s.stopColor)).toEqual(
        expect.arrayContaining([logoHex.red, logoHex.coral, logoHex.blue]),
      );
      expect(Math.max(...stops.map((s) => s.stopOpacity as number))).toBe(
        GLOW_OPACITY.light,
      );
    }
  });

  it("runs at lower opacity on Đêm", () => {
    const stops = stopsOf(render(<BrandGlow />, "dem").root);
    expect(Math.max(...stops.map((s) => s.stopOpacity as number))).toBe(
      GLOW_OPACITY.dark,
    );
    expect(GLOW_OPACITY.dark).toBeLessThan(GLOW_OPACITY.light);
  });

  it("draws nothing in high contrast", () => {
    expect(blooms("tuong-phan-cao")).toHaveLength(0);
    expect(
      hosts(render(<BrandGlow />, "tuong-phan-cao").root, () => true),
    ).toHaveLength(0);
    expect(themes["tuong-phan-cao"].appearance).toBe("high-contrast");
  });

  it("is hidden from screen readers and never takes touches", () => {
    const { root } = render(<BrandGlow />);
    const [wrapper] = hosts(root, (p) => p.pointerEvents === "none");
    expect(wrapper!.props.accessibilityElementsHidden).toBe(true);
  });
});

describe("CodeField", () => {
  const field = (
    props: Partial<React.ComponentProps<typeof CodeField>> = {},
  ) => {
    const onChange = vi.fn();
    const onComplete = vi.fn();
    const ui = render(
      <CodeField
        label="Mã xác minh"
        value=""
        onChange={onChange}
        onComplete={onComplete}
        {...props}
      />,
    );
    const input = ui.root.findAll((n) => n.type === "input")[0]!;
    return { ...ui, onChange, onComplete, input };
  };

  it("draws six boxes over one labelled numeric input", () => {
    const { root, input } = field({ value: "12" });
    expect(
      root
        .findAll(
          (n) =>
            typeof n.props.testID === "string" &&
            n.props.testID.startsWith("code-box-"),
        )
        .filter((n) => typeof n.type === "string"),
    ).toHaveLength(6);
    expect(input.props.accessibilityLabel).toBe("Mã xác minh");
    expect(input.props.keyboardType).toBe("number-pad");
    expect(input.props.textContentType).toBe("oneTimeCode");
    expect(input.props.maxLength).toBe(6);
  });

  it("keeps digits only and completes once on the sixth", () => {
    const { input, onChange, onComplete } = field({ value: "12345" });
    act(() => (input.props.onChangeText as (t: string) => void)("12a3456"));
    expect(onChange).toHaveBeenCalledWith("123456");
    expect(onComplete).toHaveBeenCalledOnce();
    expect(onComplete).toHaveBeenCalledWith("123456");
  });

  it("fills every box from a paste and trims extras", () => {
    const { input, onChange, onComplete } = field();
    act(() => (input.props.onChangeText as (t: string) => void)("987 654 321"));
    expect(onChange).toHaveBeenCalledWith("987654");
    expect(onComplete).toHaveBeenCalledWith("987654");
  });

  it("does not complete a partial code", () => {
    const { input, onComplete } = field();
    act(() => (input.props.onChangeText as (t: string) => void)("123"));
    expect(onComplete).not.toHaveBeenCalled();
  });

  it("shows an error as an alert and marks the boxes", () => {
    const { root } = field({ value: "111111", error: "Mã không đúng" });
    expect(byRole(root, "alert")).toHaveLength(1);
    const box = root.findAll(
      (n) => n.props.testID === "code-box-0" && typeof n.type === "string",
    )[0]!;
    expect(styleOf(box).borderColor).toBe(themes.lam.colors.danger);
  });
});

describe("Button size", () => {
  it("lg is a 52pt primary action", () => {
    const { root } = render(<Button title="Tiếp tục" size="lg" />);
    expect(styleOf(byRole(root, "button")[0]!).minHeight).toBe(52);
  });
});
