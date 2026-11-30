import React from "react";
import { act } from "react-test-renderer";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { themes } from "@notrelix/ui-mobile";
import { AuthHero } from "../auth-hero";
import { SIGN_IN_COPY as copy } from "../sign-in-copy";
import { SignInScreen, type SignInScreenProps } from "../sign-in-screen";
import {
  SignInError,
  createFakeSignInGateway,
  type SignInGateway,
} from "../sign-in-gateway";
import { __emitKeyboard, __haptics, __setReducedMotion } from "./mocks";
import {
  byLabel,
  byRole,
  hosts,
  input,
  press,
  render,
  styleOf,
  textOf,
  type,
  type Node,
} from "./render";

const fake = createFakeSignInGateway(0);

function screen(
  props: Partial<SignInScreenProps> = {},
  theme: Parameters<typeof render>[1] = "lam",
) {
  const handlers = {
    onDone: vi.fn(),
    onSignUp: vi.fn(),
    onForgotPassword: vi.fn(),
    onOpenWeb: vi.fn(),
  };
  const ui = render(
    <SignInScreen gateway={fake} {...handlers} {...props} />,
    theme,
  );
  return { ...ui, ...handlers };
}

const allText = (root: Node) => textOf(root as never);

/** Drives the screen to the password step. */
async function toPassword(ui: ReturnType<typeof screen>) {
  await type(input(ui.root, copy.email), "an@congty.vn");
  await press(byLabel(ui.root, copy.continue)[0]!);
}
async function toCode(ui: ReturnType<typeof screen>) {
  await toPassword(ui);
  await type(input(ui.root, copy.password), "matkhau-dai");
  await press(byLabel(ui.root, copy.signIn)[0]!);
}

beforeEach(() => {
  __haptics.length = 0;
  __setReducedMotion(false);
});

describe("sign-in: email step", () => {
  it("shows the brand hero, the form card and the web options", () => {
    const { root } = screen();
    const text = allText(root);
    expect(text).toContain(copy.wordmark);
    expect(text).toContain(copy.tagline);
    expect(text).toContain(copy.titles.email);
    expect(text).toContain(copy.or);
    expect(
      root.findAll((n) => (n.type as unknown) === "svg").length,
    ).toBeGreaterThan(0);
    for (const label of [
      copy.google,
      copy.microsoft,
      copy.sso,
      copy.signUp,
      copy.terms,
      copy.privacy,
    ]) {
      expect(byLabel(root, label), label).toHaveLength(1);
    }
    expect(input(root, copy.email).props.keyboardType).toBe("email-address");
  });

  it("has a solid accent 52pt primary action", () => {
    const { root } = screen();
    const primary = byLabel(root, copy.continue)[0]!;
    expect(styleOf(primary).backgroundColor).toBe(themes.lam.colors.accent);
    expect(styleOf(primary).minHeight).toBe(52);
  });

  it("opens the web flows and sign-up", async () => {
    const ui = screen();
    await press(byLabel(ui.root, copy.google)[0]!);
    await press(byLabel(ui.root, copy.sso)[0]!);
    await press(byLabel(ui.root, copy.privacy)[0]!);
    await press(byLabel(ui.root, copy.signUp)[0]!);
    expect(ui.onOpenWeb.mock.calls.map((c) => c[0])).toEqual([
      "google",
      "sso",
      "privacy",
    ]);
    expect(ui.onSignUp).toHaveBeenCalledOnce();
  });

  it("keeps every control labelled and at least 44pt", () => {
    const { root } = screen();
    for (const control of byRole(root, "button")) {
      expect(control.props.accessibilityLabel, "label").toBeTruthy();
      const style = styleOf(control);
      if (typeof style.minHeight === "number")
        expect(style.minHeight).toBeGreaterThanOrEqual(44);
    }
  });
});

describe("sign-in: password step", () => {
  it("collapses the email to a chip with Đổi and reveals the password field", async () => {
    const ui = screen();
    await toPassword(ui);
    expect(
      ui.root.findAll(
        (n) => n.type === "input" && n.props.accessibilityLabel === copy.email,
      ),
    ).toHaveLength(0);
    expect(allText(ui.root)).toContain("an@congty.vn");
    expect(byLabel(ui.root, copy.changeEmail)).toHaveLength(1);
    const password = input(ui.root, copy.password);
    expect(password.props.secureTextEntry).toBe(true);
    expect(password.props.autoFocus).toBe(true);
    expect(byLabel(ui.root, copy.forgot)).toHaveLength(1);
    expect(byLabel(ui.root, copy.google)).toHaveLength(0);
  });

  it("goes back to the email, keeping it", async () => {
    const ui = screen();
    await toPassword(ui);
    await press(byLabel(ui.root, copy.changeEmail)[0]!);
    expect(input(ui.root, copy.email).props.value).toBe("an@congty.vn");
  });

  it("offers forgot password", async () => {
    const ui = screen();
    await toPassword(ui);
    await press(byLabel(ui.root, copy.forgot)[0]!);
    expect(ui.onForgotPassword).toHaveBeenCalledOnce();
  });
});

describe("sign-in: code step", () => {
  it("shows six boxes and a recovery link, then auto-submits on the sixth digit", async () => {
    const ui = screen();
    await toCode(ui);
    expect(allText(ui.root)).toContain(copy.titles.code);
    expect(
      ui.root.findAll(
        (n) =>
          typeof n.type === "string" &&
          typeof n.props.testID === "string" &&
          n.props.testID.startsWith("code-box-"),
      ),
    ).toHaveLength(6);
    expect(byLabel(ui.root, copy.useRecovery)).toHaveLength(1);
    await type(input(ui.root, copy.codeLabel), "123456");
    expect(allText(ui.root)).toContain(copy.titles.workspaces);
  });

  it("accepts a pasted code", async () => {
    const ui = screen();
    await toCode(ui);
    await type(input(ui.root, copy.codeLabel), "654 321");
    expect(allText(ui.root)).toContain(copy.titles.workspaces);
  });

  it("switches to a recovery code field and back", async () => {
    const ui = screen();
    await toCode(ui);
    await press(byLabel(ui.root, copy.useRecovery)[0]!);
    expect(input(ui.root, copy.recoveryLabel)).toBeDefined();
    expect(byLabel(ui.root, copy.useCode)).toHaveLength(1);
    await press(byLabel(ui.root, copy.useCode)[0]!);
    expect(input(ui.root, copy.codeLabel)).toBeDefined();
  });

  it("lists workspaces and picks one", async () => {
    const ui = screen();
    await toCode(ui);
    await type(input(ui.root, copy.codeLabel), "123456");
    const rows = byRole(ui.root, "button").filter((n) =>
      String(n.props.accessibilityLabel).includes("Notrelix Product"),
    );
    await press(rows[0]!);
    expect(ui.onDone).toHaveBeenCalledWith({
      id: "ws-product",
      name: "Notrelix Product",
    });
  });
});

describe("sign-in: error", () => {
  it("rejects a malformed email inline with an error haptic", async () => {
    const ui = screen();
    await type(input(ui.root, copy.email), "khong-hop-le");
    await press(byLabel(ui.root, copy.continue)[0]!);
    expect(allText(ui.root)).toContain(copy.errors.invalid_email);
    expect(byRole(ui.root, "alert")).toHaveLength(1);
    expect(__haptics).toContain("notification:error");
    expect(input(ui.root, copy.email)).toBeDefined();
  });

  it("shows a wrong password under the field and stays on the step", async () => {
    const ui = screen();
    await toPassword(ui);
    await type(input(ui.root, copy.password), "ngan");
    await press(byLabel(ui.root, copy.signIn)[0]!);
    expect(allText(ui.root)).toContain(copy.errors.invalid_credentials);
    expect(styleOf(input(ui.root, copy.password)).borderColor).toBe(
      themes.lam.colors.danger,
    );
    expect(__haptics).toContain("notification:error");
  });

  it("shows a wrong code on the boxes and lets the user retry", async () => {
    const ui = screen();
    await toCode(ui);
    await type(input(ui.root, copy.codeLabel), "000000");
    expect(allText(ui.root)).toContain(copy.errors.invalid_code);
    expect(allText(ui.root)).toContain(copy.titles.code);
    await type(input(ui.root, copy.codeLabel), "11");
    expect(allText(ui.root)).not.toContain(copy.errors.invalid_code);
  });

  it("reports a network failure", async () => {
    const down: SignInGateway = {
      ...fake,
      identify: () => Promise.reject(new Error("offline")),
    };
    const ui = screen({ gateway: down });
    await type(input(ui.root, copy.email), "an@congty.vn");
    await press(byLabel(ui.root, copy.continue)[0]!);
    expect(allText(ui.root)).toContain(copy.errors.network);
    const typed: SignInGateway = {
      ...fake,
      identify: () => Promise.reject(new SignInError("invalid_email")),
    };
    const again = screen({ gateway: typed });
    await type(input(again.root, copy.email), "an@congty.vn");
    await press(byLabel(again.root, copy.continue)[0]!);
    expect(allText(again.root)).toContain(copy.errors.invalid_email);
  });
});

describe("sign-in: loading", () => {
  it("shows a busy primary button and locks the fields until the step resolves", async () => {
    let release!: () => void;
    const slow: SignInGateway = {
      ...fake,
      identify: () => new Promise<void>((resolve) => (release = resolve)),
    };
    const ui = screen({ gateway: slow });
    await type(input(ui.root, copy.email), "an@congty.vn");
    await press(byLabel(ui.root, copy.continue)[0]!);
    const busy = byLabel(ui.root, copy.continue)[0]!;
    expect(busy.props.accessibilityState).toEqual({
      disabled: true,
      busy: true,
    });
    expect(input(ui.root, copy.email).props.editable).toBe(false);
    await act(async () => release());
    expect(allText(ui.root)).toContain(copy.password);
  });

  it("ignores a second press while loading", async () => {
    const identify = vi.fn(() => new Promise<void>(() => {}));
    const ui = screen({ gateway: { ...fake, identify } });
    await type(input(ui.root, copy.email), "an@congty.vn");
    await press(byLabel(ui.root, copy.continue)[0]!);
    await press(byLabel(ui.root, copy.continue)[0]!);
    expect(identify).toHaveBeenCalledOnce();
  });
});

describe("sign-in: keyboard and hero", () => {
  it("compresses the hero while the keyboard is up", async () => {
    const ui = screen();
    expect(ui.root.findByType(AuthHero).props.compact).toBe(false);
    await act(async () => __emitKeyboard("show"));
    expect(ui.root.findByType(AuthHero).props.compact).toBe(true);
    await act(async () => __emitKeyboard("hide"));
    expect(ui.root.findByType(AuthHero).props.compact).toBe(false);
  });

  it("sizes the logo 72 at rest and 40 compact, and fades the tagline", () => {
    const widthOf = (compact: boolean) => {
      const { root } = render(<AuthHero compact={compact} />);
      const animated = root.findAll(
        (n) => (n.type as unknown) === "animated-view",
      );
      return { logo: styleOf(animated[0]!), tagline: styleOf(animated[1]!) };
    };
    expect(widthOf(false).logo.width).toBe(72);
    expect(widthOf(true).logo.width).toBe(40);
    expect(widthOf(false).tagline.opacity).toBe(1);
    expect(widthOf(true).tagline.opacity).toBe(0);
  });

  it("scales the logo in on mount, and only fades with Reduce Motion", () => {
    const logo = () => {
      const { root } = render(<AuthHero compact={false} />);
      return styleOf(
        root.findAll((n) => (n.type as unknown) === "animated-view")[0]!,
      );
    };
    expect(logo().opacity).toBe(0);
    expect(logo().transform).toEqual([{ scale: 0.9 }]);
    __setReducedMotion(true);
    expect(logo().transform).toEqual([]);
  });
});

describe("sign-in: themes", () => {
  const glow = (id: Parameters<typeof render>[1]) =>
    screen({}, id).root.findAll(
      (n) => (n.type as unknown) === "radial-gradient",
    ).length;

  it("draws the glow on Lam and Đêm and none in high contrast", () => {
    expect(glow("lam")).toBe(3);
    expect(glow("dem")).toBe(3);
    expect(glow("tuong-phan-cao")).toBe(0);
  });

  it("puts the form on the panel surface with a 24pt top radius", () => {
    const { root } = screen();
    const card = hosts(
      root,
      (p) =>
        styleOf({ props: p } as unknown as Node).borderTopLeftRadius === 24,
    )[0]!;
    expect(styleOf(card).backgroundColor).toBe(themes.lam.colors.panel);
    const hc = screen({}, "tuong-phan-cao");
    const hcCard = hosts(
      hc.root,
      (p) =>
        styleOf({ props: p } as unknown as Node).borderTopLeftRadius === 24,
    )[0]!;
    expect(styleOf(hcCard).borderWidth).toBe(2);
  });

  it("runs the primary action in each theme's accent", () => {
    for (const id of ["lam", "dem", "tuong-phan-cao"] as const) {
      const { root } = screen({}, id);
      expect(styleOf(byLabel(root, copy.continue)[0]!).backgroundColor).toBe(
        themes[id].colors.accent,
      );
    }
  });
});
