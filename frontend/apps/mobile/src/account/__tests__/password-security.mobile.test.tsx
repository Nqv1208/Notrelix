import React from "react";
import { describe, expect, it, vi } from "vitest";
import { ChangePasswordScreen } from "../password-screen";
import { SecurityScreen } from "../security-screen";
import { changeProblem, checkPasswordForm } from "../password-model";
import {
  NOW,
  byRole,
  fakeClient,
  httpError,
  mount,
  pressLabel,
  summaryWire,
  textOf,
  typeInto,
  type Call,
} from "./harness";

const SUMMARY = "GET /auth/security/summary";
const CHANGE = "POST /auth/change-password";
const changes = (calls: Call[]) =>
  calls.filter((c) => c.url === "/auth/change-password");

async function fill(
  root: Parameters<typeof typeInto>[0],
  current: string,
  next: string,
  confirm = next,
) {
  await typeInto(root, "Mật khẩu hiện tại", current);
  await typeInto(root, "Mật khẩu mới", next);
  await typeInto(root, "Nhập lại mật khẩu mới", confirm);
}

const password = (
  props: Partial<React.ComponentProps<typeof ChangePasswordScreen>> = {},
) => (
  <ChangePasswordScreen
    onBack={() => {}}
    onSignedOut={() => {}}
    onOpenWeb={() => {}}
    {...props}
  />
);

describe("change password screen", () => {
  it("shows a skeleton while the security summary loads", async () => {
    const { client } = fakeClient({});
    const hang = {
      ...client,
      api: { ...client.api, get: () => new Promise(() => {}) },
    };
    const { root } = await mount(password(), hang);
    expect(byRole(root, "progressbar")).toHaveLength(1);
  });

  it("offers a retry when the summary cannot be read", async () => {
    const { client } = fakeClient({ [SUMMARY]: httpError(500) });
    const { root } = await mount(password(), client);
    expect(textOf(root)).toContain("Không tải được thông tin bảo mật");
  });

  it("sends a provider-only sign-in to the web", async () => {
    const onOpenWeb = vi.fn();
    const { client } = fakeClient({
      [SUMMARY]: summaryWire({ hasPasswordCredential: false }),
    });
    const { root } = await mount(password({ onOpenWeb }), client);
    expect(textOf(root)).toContain("chưa có mật khẩu");
    await pressLabel(root, "Mở trên web");
    expect(onOpenWeb).toHaveBeenCalledOnce();
  });

  it("checks the form before sending anything", async () => {
    const { client, calls } = fakeClient({ [SUMMARY]: summaryWire() });
    const { root } = await mount(password(), client);
    await fill(root, "oldpassword", "short");
    await pressLabel(root, "Đổi mật khẩu");
    expect(textOf(root)).toContain("ít nhất 8 ký tự");
    await fill(root, "oldpassword", "newpassword1", "newpassword2");
    await pressLabel(root, "Đổi mật khẩu");
    expect(textOf(root)).toContain("chưa khớp");
    expect(changes(calls)).toHaveLength(0);
  });

  it("changes the password, then asks to sign in again", async () => {
    const onSignedOut = vi.fn();
    const { client, calls } = fakeClient({
      [SUMMARY]: summaryWire(),
      [CHANGE]: {},
    });
    const { root } = await mount(password({ onSignedOut }), client);
    await fill(root, "oldpassword", "newpassword1");
    await pressLabel(root, "Đổi mật khẩu");
    expect(changes(calls)[0]!.body).toEqual({
      currentPassword: "oldpassword",
      newPassword: "newpassword1",
    });
    expect(textOf(root)).toContain("Đã đổi mật khẩu.");
    await pressLabel(root, "Đăng nhập lại");
    expect(onSignedOut).toHaveBeenCalledOnce();
  });

  it("names a wrong current password on its own field", async () => {
    const { client } = fakeClient({
      [SUMMARY]: summaryWire(),
      [CHANGE]: httpError(400, {
        code: "identity.auth.invalid-current-password",
      }),
    });
    const { root } = await mount(password(), client);
    await fill(root, "wrongold", "newpassword1");
    await pressLabel(root, "Đổi mật khẩu");
    expect(textOf(root)).toContain("Mật khẩu hiện tại chưa đúng.");
    expect(textOf(root)).not.toContain("Đã đổi mật khẩu.");
  });

  it("asks for a second-factor code first when two-factor is on, and quotes the proof", async () => {
    const { client, calls } = fakeClient({
      [SUMMARY]: summaryWire({
        mfa: { isEnabled: true, recoveryCodesRemaining: 4 },
      }),
      "POST /auth/step-up/requirement": {
        requiredFactor: "MfaChallenge",
        challengeToken: "c1",
      },
      "POST /auth/step-up/mfa": { proofToken: "proof-9" },
      [CHANGE]: {},
    });
    const { root } = await mount(password(), client);
    await fill(root, "oldpassword", "newpassword1");
    await pressLabel(root, "Đổi mật khẩu");
    expect(textOf(root)).toContain("Nhập mã 6 số");
    const code = root.findAll(
      (n) => typeof n.props.onComplete === "function",
    )[0]!;
    const { act } = await import("react-test-renderer");
    await act(async () => {
      await (code.props.onComplete as (c: string) => Promise<void>)("123456");
    });
    expect(changes(calls)[0]!.body).toMatchObject({ stepUpToken: "proof-9" });
  });
});

describe("password model", () => {
  it("flags each problem on its field", () => {
    expect(
      checkPasswordForm({
        current: "",
        next: "longenough",
        confirm: "longenough",
      })?.field,
    ).toBe("current");
    expect(
      checkPasswordForm({ current: "a", next: "short", confirm: "short" })
        ?.field,
    ).toBe("next");
    expect(
      checkPasswordForm({
        current: "same-pass",
        next: "same-pass",
        confirm: "same-pass",
      })?.message,
    ).toContain("khác");
    expect(
      checkPasswordForm({
        current: "a",
        next: "longenough",
        confirm: "different1",
      })?.field,
    ).toBe("confirm");
    expect(
      checkPasswordForm({
        current: "a",
        next: "longenough",
        confirm: "longenough",
      }),
    ).toBeNull();
  });
  it("reads refusals", () => {
    expect(
      changeProblem({ status: 429, details: { retryAfterSeconds: 30 } })
        .message,
    ).toContain("30 giây");
    expect(changeProblem({ status: 500 }).field).toBe("form");
    expect(
      changeProblem({ code: "identity.security.step-up-invalid-code" }).message,
    ).toContain("Mã");
  });
});

describe("security screen", () => {
  const screen = (
    props: Partial<React.ComponentProps<typeof SecurityScreen>> = {},
  ) => (
    <SecurityScreen
      onBack={() => {}}
      onPassword={() => {}}
      onSessions={() => {}}
      onDeleteAccount={() => {}}
      now={() => NOW}
      {...props}
    />
  );

  it("shows a skeleton, then the summary", async () => {
    const { client } = fakeClient({
      [SUMMARY]: summaryWire({ linkedProviders: ["google"] }),
    });
    const hang = {
      ...client,
      api: { ...client.api, get: () => new Promise(() => {}) },
    };
    expect(
      byRole((await mount(screen(), hang)).root, "progressbar"),
    ).toHaveLength(1);
    const { root } = await mount(screen(), client);
    const all = textOf(root);
    expect(all).toContain("đổi hôm qua 10:00");
    expect(all).toContain("Đang tắt");
    expect(all).toContain("google");
    expect(all).toContain("2");
  });

  it("offers a retry when the summary cannot be read", async () => {
    const { client } = fakeClient({ [SUMMARY]: httpError(500) });
    const { root } = await mount(screen(), client);
    expect(textOf(root)).toContain("Không tải được thông tin bảo mật");
  });

  it("links to the password, the devices and the web deletion flow", async () => {
    const onPassword = vi.fn();
    const onSessions = vi.fn();
    const onDeleteAccount = vi.fn();
    const { client } = fakeClient({ [SUMMARY]: summaryWire() });
    const { root } = await mount(
      screen({ onPassword, onSessions, onDeleteAccount }),
      client,
    );
    await pressLabel(root, "Thiết bị đã đăng nhập, 2");
    await pressLabel(root, "Xoá tài khoản");
    expect(onSessions).toHaveBeenCalledOnce();
    expect(onDeleteAccount).toHaveBeenCalledOnce();
    const row = root.findAll(
      (n) =>
        String(n.props.accessibilityLabel ?? "").startsWith("Đổi mật khẩu") &&
        typeof n.props.onPress === "function",
    )[0]!;
    (row.props.onPress as () => void)();
    expect(onPassword).toHaveBeenCalledOnce();
  });
});
