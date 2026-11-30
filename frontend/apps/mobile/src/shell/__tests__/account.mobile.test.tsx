import React from "react";
import { describe, expect, it, vi } from "vitest";
import { AccountView, themeSummary } from "../screens/account-screen";
import { byLabel, press, render, textOf } from "./render";

vi.mock("expo-constants", () => ({
  default: { expoConfig: { version: "0.1.0" } },
}));

function account() {
  const handlers = {
    onClose: vi.fn(),
    onSwitchWorkspace: vi.fn(),
    onAppearance: vi.fn(),
    onNotifications: vi.fn(),
    onSecurity: vi.fn(),
    onSessions: vi.fn(),
    onSignOut: vi.fn(),
  };
  const ui = render(
    <AccountView
      userName="Nguyễn Thu Hà"
      email="ha.nguyen@minhan.vn"
      workspace={{ id: "a", name: "Minh An Group", memberCount: 128 }}
      role="admin"
      themeValue={themeSummary("lam")}
      {...handlers}
    />,
  );
  return { ...ui, ...handlers };
}

describe("account screen", () => {
  it("shows who is signed in, the workspace, the theme in force and the version", () => {
    const text = textOf(account().root as never);
    expect(text).toContain("Nguyễn Thu Hà");
    expect(text).toContain("ha.nguyen@minhan.vn");
    expect(text).toContain("Quản trị viên");
    expect(text).toContain("Minh An Group");
    expect(text).toContain("128 thành viên");
    expect(text).toContain("Lam Notrelix");
    expect(text).toContain("Notrelix 0.1.0");
  });

  it("opens the settings, the workspace switch, and signs out", async () => {
    const ui = account();
    await press(byLabel(ui.root, "Giao diện, Lam Notrelix")[0]!);
    await press(byLabel(ui.root, "Thông báo")[0]!);
    await press(byLabel(ui.root, "Bảo mật và đăng nhập")[0]!);
    await press(byLabel(ui.root, "Thiết bị đã đăng nhập")[0]!);
    await press(byLabel(ui.root, "Chuyển workspace")[0]!);
    await press(byLabel(ui.root, "Đăng xuất")[0]!);
    await press(byLabel(ui.root, "Xong")[0]!);
    expect(ui.onAppearance).toHaveBeenCalled();
    expect(ui.onNotifications).toHaveBeenCalled();
    expect(ui.onSecurity).toHaveBeenCalled();
    expect(ui.onSessions).toHaveBeenCalled();
    expect(ui.onSwitchWorkspace).toHaveBeenCalled();
    expect(ui.onSignOut).toHaveBeenCalled();
    expect(ui.onClose).toHaveBeenCalled();
  });

  it("names the theme the person follows", () => {
    expect(themeSummary("system")).toBe("Theo hệ thống");
    expect(themeSummary("dem")).toBe("Đêm");
  });
});
