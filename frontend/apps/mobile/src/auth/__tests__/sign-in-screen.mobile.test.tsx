import React from "react";
import { act } from "react-test-renderer";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { themes } from "@notrelix/ui-mobile";
import { SIGN_IN_COPY as copy } from "../sign-in-copy";
import { SignInScreen, type SignInScreenProps } from "../sign-in-screen";
import { SignInError, type SignInGateway } from "../sign-in-gateway";
import {
  WORKSPACES,
  createFakeGateway,
  type FakeSignInGateway,
} from "../../dev/fake-sign-in-gateway";
import { __emitKeyboard, __haptics, __setReducedMotion } from "./mocks";
import {
  byLabel,
  byRole,
  input,
  press,
  render,
  styleOf,
  textOf,
  type,
  type Node,
} from "./render";

function screen(
  props: Partial<SignInScreenProps> = {},
  theme: Parameters<typeof render>[1] = "lam",
) {
  const handlers = { onDone: vi.fn(), onOpenWeb: vi.fn() };
  const gateway = (props.gateway ?? createFakeGateway()) as FakeSignInGateway;
  const ui = render(
    <SignInScreen {...handlers} {...props} gateway={gateway} />,
    theme,
  );
  return { ...ui, ...handlers, gateway };
}

const allText = (root: Node) => textOf(root as never);

async function toPassword(ui: ReturnType<typeof screen>) {
  await type(input(ui.root, copy.email), "an@congty.vn");
  await press(byLabel(ui.root, copy.continue)[0]!);
}
async function toCode(ui: ReturnType<typeof screen>) {
  await toPassword(ui);
  await type(input(ui.root, copy.password), "matkhau-dai");
  await press(byLabel(ui.root, copy.signIn)[0]!);
}
const failing = (failure: ConstructorParameters<typeof SignInError>[0]) => {
  const gateway = createFakeGateway();
  gateway.signIn = async () => {
    throw new SignInError(failure);
  };
  return gateway as SignInGateway & { calls: string[] };
};

beforeEach(() => {
  __haptics.length = 0;
  __setReducedMotion(false);
  __emitKeyboard("hide");
});

describe("sign-in: email step (Login-Pro)", () => {
  it("shows the mark, the title, the email field and the four sign-in options", () => {
    const { root } = screen();
    const text = allText(root);
    expect(byLabel(root, copy.wordmark)).not.toHaveLength(0);
    expect(text).toContain(copy.titles.email);
    expect(text).toContain(copy.subtitles.email);
    expect(text).toContain(copy.or);
    for (const label of [
      copy.apple,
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
    expect(input(root, copy.email).props.placeholder).toBe(
      copy.emailPlaceholder,
    );
  });

  it("is white with a solid accent 52pt primary and 48pt outlined social buttons", () => {
    const { root } = screen();
    const primary = byLabel(root, copy.continue)[0]!;
    expect(styleOf(primary).backgroundColor).toBe(themes.lam.colors.accent);
    expect(styleOf(primary).minHeight).toBe(52);
    expect(styleOf(primary).borderRadius).toBe(14);
    const google = byLabel(root, copy.google)[0]!;
    expect(styleOf(google).minHeight).toBe(48);
    expect(styleOf(google).borderColor).toBe(themes.lam.colors.lineStrong);
    expect(styleOf(google).backgroundColor).toBe(themes.lam.colors.panel);
    const apple = byLabel(root, copy.apple)[0]!;
    expect(styleOf(apple).backgroundColor).toBe(themes.lam.colors.inverse);
  });

  it("opens the web flows in the in-app browser", async () => {
    const ui = screen();
    for (const label of [
      copy.apple,
      copy.google,
      copy.microsoft,
      copy.sso,
      copy.signUp,
      copy.terms,
      copy.privacy,
    ])
      await press(byLabel(ui.root, label)[0]!);
    expect(ui.onOpenWeb.mock.calls.map((c) => c[0])).toEqual([
      "apple",
      "google",
      "microsoft",
      "sso",
      "sign-up",
      "terms",
      "privacy",
    ]);
  });

  it("rejects a malformed email without calling the server", async () => {
    const ui = screen();
    await type(input(ui.root, copy.email), "an@congty");
    await press(byLabel(ui.root, copy.continue)[0]!);
    expect(allText(ui.root)).toContain(copy.errors.invalid_email);
    expect(ui.gateway.calls).toEqual([]);
    expect(__haptics).toContain("notification:error");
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

  it("says the last session ended when it expired", () => {
    const { root } = screen({ expired: true });
    expect(allText(root)).toContain(copy.sessionExpired);
  });

  it("is offline-aware: no connection shows the network message", async () => {
    const gateway = createFakeGateway();
    gateway.identify = async () => {
      throw new SignInError("network");
    };
    const ui = screen({ gateway });
    await type(input(ui.root, copy.email), "an@congty.vn");
    await press(byLabel(ui.root, copy.continue)[0]!);
    expect(allText(ui.root)).toContain(copy.errors.network);
  });

  it("an email that signs in through its company shows the SSO message", async () => {
    const gateway = createFakeGateway();
    gateway.identify = async () => {
      throw new SignInError("sso_required");
    };
    const ui = screen({ gateway });
    await type(input(ui.root, copy.email), "an@minhan.vn");
    await press(byLabel(ui.root, copy.continue)[0]!);
    expect(allText(ui.root)).toContain(copy.errors.sso_required);
  });
});

describe("sign-in: keyboard (Login-SE-Keyboard)", () => {
  it("compresses the header to an inline mark and drops the options while the keyboard is up", () => {
    const ui = screen();
    act(() => __emitKeyboard("show"));
    const text = allText(ui.root);
    expect(text).toContain(copy.wordmark);
    expect(text).not.toContain(copy.subtitles.email);
    expect(byLabel(ui.root, copy.google)).toHaveLength(0);
    expect(byLabel(ui.root, copy.continue)).toHaveLength(1);
    act(() => __emitKeyboard("hide"));
    expect(byLabel(ui.root, copy.google)).toHaveLength(1);
  });
});

describe("sign-in: password step", () => {
  it("grows in place: back link, title, the email as subtitle, a password field and no social options", async () => {
    const ui = screen();
    await toPassword(ui);
    expect(allText(ui.root)).toContain(copy.titles.password);
    expect(allText(ui.root)).toContain("an@congty.vn");
    expect(byLabel(ui.root, copy.back.password)).toHaveLength(1);
    expect(byLabel(ui.root, copy.google)).toHaveLength(0);
    const field = input(ui.root, copy.password);
    expect(field.props.secureTextEntry).toBe(true);
    expect(field.props.textContentType).toBe("password");
  });

  it("shows and hides the password", async () => {
    const ui = screen();
    await toPassword(ui);
    await press(byLabel(ui.root, copy.showPassword)[0]!);
    expect(input(ui.root, copy.password).props.secureTextEntry).toBe(false);
    await press(byLabel(ui.root, copy.hidePassword)[0]!);
    expect(input(ui.root, copy.password).props.secureTextEntry).toBe(true);
  });

  it("is busy while signing in: the field is disabled and the button says what it does", async () => {
    vi.useFakeTimers();
    const ui = screen({ gateway: createFakeGateway({ delayMs: 500 }) });
    await type(input(ui.root, copy.email), "an@congty.vn");
    await press(byLabel(ui.root, copy.continue)[0]!);
    await act(async () => void (await vi.advanceTimersByTimeAsync(500)));
    await type(input(ui.root, copy.password), "matkhau-dai");
    await press(byLabel(ui.root, copy.signIn)[0]!);

    const button = byLabel(ui.root, copy.signIn)[0]!;
    expect(button.props.accessibilityState).toMatchObject({
      busy: true,
      disabled: true,
    });
    expect(allText(ui.root)).toContain(copy.signingIn);
    expect(input(ui.root, copy.password).props.editable).toBe(false);
    expect(byLabel(ui.root, copy.back.password)[0]!.props.disabled).toBe(true);
    // The brand loader is the busy indicator.
    expect(byLabel(ui.root, "Đang tải")).not.toHaveLength(0);

    await act(async () => void (await vi.advanceTimersByTimeAsync(500)));
    expect(allText(ui.root)).toContain(copy.titles.code);
    vi.useRealTimers();
  });

  it("a wrong password stays here with the message and an error haptic", async () => {
    const ui = screen();
    await toPassword(ui);
    await type(input(ui.root, copy.password), "short");
    await press(byLabel(ui.root, copy.signIn)[0]!);
    expect(allText(ui.root)).toContain(copy.errors.invalid_credentials);
    expect(allText(ui.root)).toContain(copy.titles.password);
    expect(__haptics).toContain("notification:error");
  });

  it.each([
    ["locked", copy.errors.locked],
    ["network", copy.errors.network],
    ["email_unconfirmed", copy.errors.email_unconfirmed],
    ["enroll_required", copy.errors.enroll_required],
  ] as const)("shows the %s refusal", async (failure, message) => {
    const ui = screen({ gateway: failing(failure) });
    await toPassword(ui);
    await type(input(ui.root, copy.password), "matkhau-dai");
    await press(byLabel(ui.root, copy.signIn)[0]!);
    expect(allText(ui.root)).toContain(message);
  });

  it("goes back to the email, keeping the address", async () => {
    const ui = screen();
    await toPassword(ui);
    await press(byLabel(ui.root, copy.back.password)[0]!);
    expect(input(ui.root, copy.email).props.value).toBe("an@congty.vn");
  });
});

describe("sign-in: forgot password (Auth-Forgot)", () => {
  it("sends the link and confirms without saying whether the address exists", async () => {
    const ui = screen();
    await toPassword(ui);
    await press(byLabel(ui.root, copy.forgot)[0]!);
    expect(allText(ui.root)).toContain(copy.titles.forgot);
    expect(allText(ui.root)).toContain(copy.forgotNote);
    expect(input(ui.root, copy.forgotEmail).props.value).toBe("an@congty.vn");
    await press(byLabel(ui.root, copy.sendReset)[0]!);
    expect(ui.gateway.calls).toContain("forgot:an@congty.vn");
    expect(allText(ui.root)).toContain(copy.forgotSent);
    await press(byLabel(ui.root, copy.backToSignIn)[0]!);
    expect(allText(ui.root)).toContain(copy.titles.password);
  });
});

describe("sign-in: code step (Auth-Code)", () => {
  it("shows six boxes, no visible label, and submits on the sixth digit", async () => {
    const ui = screen();
    await toCode(ui);
    expect(allText(ui.root)).toContain(copy.titles.code);
    expect(allText(ui.root)).toContain(copy.codeAuto);
    expect(allText(ui.root)).not.toContain(copy.codeLabel);
    const boxes = ui.root.findAll(
      (n) =>
        typeof n.type === "string" &&
        String(n.props.testID ?? "").startsWith("code-box-"),
    );
    expect(boxes).toHaveLength(6);
    expect(styleOf(boxes[0]!).minHeight).toBe(60);
    await type(input(ui.root, copy.codeLabel), "482193");
    expect(ui.gateway.calls).toContain("verify:482193:false");
  });

  it("a pasted code fills every box and submits once", async () => {
    const ui = screen();
    await toCode(ui);
    await type(input(ui.root, copy.codeLabel), "48-21 93x");
    expect(ui.gateway.calls.filter((c) => c.startsWith("verify"))).toEqual([
      "verify:482193:false",
    ]);
  });

  it("a wrong code shows the error and an error haptic", async () => {
    const ui = screen();
    await toCode(ui);
    await type(input(ui.root, copy.codeLabel), "000000");
    expect(allText(ui.root)).toContain(copy.errors.invalid_code);
    expect(__haptics).toContain("notification:error");
  });

  it("takes a recovery code instead", async () => {
    const ui = screen();
    await toCode(ui);
    await press(byLabel(ui.root, copy.useRecovery)[0]!);
    expect(allText(ui.root)).toContain(copy.recoverySubtitle);
    await type(input(ui.root, copy.recoveryLabel), "ABCD-EFGH");
    await press(byLabel(ui.root, copy.verify)[0]!);
    expect(ui.gateway.calls).toContain("verify:ABCD-EFGH:true");
  });

  it("goes back to the password", async () => {
    const ui = screen();
    await toCode(ui);
    await press(byLabel(ui.root, copy.back.code)[0]!);
    expect(allText(ui.root)).toContain(copy.titles.password);
  });
});

describe("sign-in: workspaces (Auth-Workspace)", () => {
  it("several workspaces ask which to open", async () => {
    const ui = screen({ gateway: createFakeGateway({ code: false }) });
    await toPassword(ui);
    await type(input(ui.root, copy.password), "matkhau-dai");
    await press(byLabel(ui.root, copy.signIn)[0]!);

    expect(allText(ui.root)).toContain(copy.titles.workspaces);
    expect(allText(ui.root)).toContain(copy.workspacesOf("an@congty.vn", 2));
    expect(allText(ui.root)).toContain(copy.members(128));
    expect(ui.onDone).not.toHaveBeenCalled();
    await press(byLabel(ui.root, "Minh An Retail")[0]!);
    expect(ui.onDone).toHaveBeenCalledWith(WORKSPACES[1]);
  });

  it("one workspace opens at once and none still finishes", async () => {
    for (const rows of [[WORKSPACES[0]!], []]) {
      const ui = screen({
        gateway: createFakeGateway({ code: false, workspaces: rows }),
      });
      await toPassword(ui);
      await type(input(ui.root, copy.password), "matkhau-dai");
      await press(byLabel(ui.root, copy.signIn)[0]!);
      expect(ui.onDone).toHaveBeenCalledWith(rows[0] ?? null);
    }
  });

  it("another account signs out and starts over", async () => {
    const ui = screen({ gateway: createFakeGateway({ code: false }) });
    await toPassword(ui);
    await type(input(ui.root, copy.password), "matkhau-dai");
    await press(byLabel(ui.root, copy.signIn)[0]!);
    await press(byLabel(ui.root, copy.anotherAccount)[0]!);
    expect(ui.gateway.calls).toContain("signOut");
    expect(allText(ui.root)).toContain(copy.titles.email);
  });
});

describe("sign-in: themes", () => {
  it.each(["lam", "dem"] as const)(
    "paints with the %s theme's panel and accent",
    (id) => {
      const { root } = screen({}, id);
      const primary = byLabel(root, copy.continue)[0]!;
      expect(styleOf(primary).backgroundColor).toBe(themes[id].colors.accent);
    },
  );

  it("uses no colour literals of its own", async () => {
    const { readFileSync, readdirSync } = await import("node:fs");
    const { join } = await import("node:path");
    const dir = join(__dirname, "..");
    const offenders = readdirSync(dir)
      .filter((f) => /\.tsx?$/.test(f))
      .filter((f) =>
        /#[0-9a-fA-F]{3,8}\b|\brgba?\(/.test(
          readFileSync(join(dir, f), "utf8"),
        ),
      );
    expect(offenders).toEqual([]);
  });
});
