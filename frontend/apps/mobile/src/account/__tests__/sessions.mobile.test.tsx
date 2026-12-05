import React from "react";
import { describe, expect, it, vi } from "vitest";
import type { AccountSession } from "@notrelix/features-account/core";
import { SessionsScreen } from "../sessions-screen";
import { activeSessions, sessionSubtitle, whenVi } from "../sessions-model";
import {
  NOW,
  byLabel,
  byRole,
  fakeClient,
  httpError,
  mount,
  hosts,
  pressLabel,
  pressLabelLike,
  sessionsWire,
  textOf,
  typeInto,
  type Call,
  type Node,
} from "./harness";

const LIST = "GET /auth/sessions";
const screen = (onOpenWeb = () => {}) => (
  <SessionsScreen onBack={() => {}} onOpenWeb={onOpenWeb} now={() => NOW} />
);
const posts = (calls: Call[]) => calls.filter((c) => c.method === "POST");

describe("sessions screen", () => {
  it("shows a skeleton while loading", async () => {
    const { client } = fakeClient({});
    const hang = {
      ...client,
      api: { ...client.api, get: () => new Promise(() => {}) },
    };
    const { root } = await mount(screen(), hang);
    expect(byRole(root, "progressbar")).toHaveLength(1);
  });

  it("offers a retry when the list cannot be read", async () => {
    let fail = true;
    const { client } = fakeClient({
      [LIST]: () => (fail ? httpError(500) : sessionsWire),
    });
    const { root } = await mount(screen(), client);
    expect(textOf(root)).toContain("Không tải được danh sách thiết bị");
    fail = false;
    await pressLabel(root, "Thử lại");
    expect(textOf(root)).toContain("Thiết bị này");
  });

  it("lists active devices, this one first and marked, and skips revoked ones", async () => {
    const { client } = fakeClient({ [LIST]: sessionsWire });
    const { root } = await mount(screen(), client);
    const all = textOf(root);
    expect(all).toContain("2 thiết bị đang đăng nhập");
    expect(all).toContain("Thiết bị này");
    expect(all).toContain("Điện thoại · đăng nhập hôm nay 09:05 · 10.0.0.1");
    expect(all).toContain("Máy tính · đăng nhập hôm qua 16:20 · 10.0.0.2");
  });

  it("lays every device row out the same: one-line device name, a trailing pill that keeps its width", async () => {
    const { client } = fakeClient({ [LIST]: sessionsWire });
    const { root } = await mount(screen(), client);
    const titles = root.findAll(
      (n) =>
        typeof n.type === "string" &&
        n.props.numberOfLines === 1 &&
        /Safari|Chrome/.test(textOf(n)),
    );
    expect(titles).toHaveLength(2);
    let node: Node | null = byLabel(root, "Thiết bị này")[0]!;
    while (node && node.props.style?.flexShrink !== 0) node = node.parent;
    expect(node).not.toBeNull();
  });

  it("says so when no other device is signed in", async () => {
    const { client } = fakeClient({ [LIST]: [sessionsWire[0]] });
    const { root } = await mount(screen(), client);
    expect(textOf(root)).toContain(
      "Không có thiết bị nào khác đang đăng nhập.",
    );
    expect(byLabel(root, "Đăng xuất các thiết bị khác")).toHaveLength(0);
  });

  it("signs one other device out after the menu, and cannot sign out this one from the list", async () => {
    const { client, calls } = fakeClient({
      [LIST]: sessionsWire,
      "POST /auth/sessions/s2/revoke": {},
      "GET /auth/bootstrap": { accountId: "a1" },
    });
    const { root } = await mount(screen(), client);
    // This device is not a button: there is nothing to sign out from the list.
    expect(
      hosts(
        root,
        (p) =>
          String(p.accessibilityLabel ?? "").includes("10.0.0.1") &&
          p.accessibilityRole === "button",
      ),
    ).toHaveLength(0);
    await pressLabelLike(root, "10.0.0.2");
    await pressLabel(root, "Đăng xuất thiết bị này");
    expect(posts(calls).map((c) => c.url)).toContain(
      "/auth/sessions/s2/revoke",
    );
    expect(textOf(root)).toContain("Đã đăng xuất");
  });

  it("proves with the password, then signs the other devices out", async () => {
    const { client, calls } = fakeClient({
      [LIST]: sessionsWire,
      "POST /auth/step-up/requirement": { requiredFactor: "Password" },
      "POST /auth/step-up/password": { proofToken: "proof-1" },
      "POST /auth/sessions/revoke-others": { revokedCount: 1 },
    });
    const { root } = await mount(screen(), client);
    await pressLabel(root, "Đăng xuất các thiết bị khác");
    await typeInto(root, "Mật khẩu hiện tại", "hunter2hunter2");
    await pressLabel(root, "Xác nhận");
    const spent = posts(calls).find(
      (c) => c.url === "/auth/sessions/revoke-others",
    );
    expect(spent?.body).toEqual({ stepUpToken: "proof-1" });
    expect(textOf(root)).toContain("Đã đăng xuất 1 thiết bị khác");
  });

  it("keeps the sheet open and names a wrong password", async () => {
    const { client, calls } = fakeClient({
      [LIST]: sessionsWire,
      "POST /auth/step-up/requirement": { requiredFactor: "Password" },
      "POST /auth/step-up/password": httpError(400, {
        code: "identity.security.step-up-invalid-password",
      }),
    });
    const { root } = await mount(screen(), client);
    await pressLabel(root, "Đăng xuất các thiết bị khác");
    await typeInto(root, "Mật khẩu hiện tại", "wrong-wrong");
    await pressLabel(root, "Xác nhận");
    expect(textOf(root)).toContain("Mật khẩu chưa đúng.");
    expect(
      posts(calls).some((c) => c.url === "/auth/sessions/revoke-others"),
    ).toBe(false);
  });

  it("asks for the code of a second factor", async () => {
    const { client } = fakeClient({
      [LIST]: sessionsWire,
      "POST /auth/step-up/requirement": {
        requiredFactor: "MfaChallenge",
        challengeToken: "c1",
      },
    });
    const { root } = await mount(screen(), client);
    await pressLabel(root, "Đăng xuất các thiết bị khác");
    expect(textOf(root)).toContain("Nhập mã 6 số");
  });

  it("sends a provider sign-in to the web for the proof", async () => {
    const onOpenWeb = vi.fn();
    const { client } = fakeClient({
      [LIST]: sessionsWire,
      "POST /auth/step-up/requirement": { requiredFactor: "OAuth" },
    });
    const { root } = await mount(screen(onOpenWeb), client);
    await pressLabel(root, "Đăng xuất các thiết bị khác");
    await pressLabel(root, "Mở trên web");
    expect(onOpenWeb).toHaveBeenCalledOnce();
  });
});

describe("sessions model", () => {
  const wire = (
    id: string,
    status: "active" | "revoked",
    isCurrent: boolean,
    createdAt: string,
  ): AccountSession =>
    ({
      id,
      status,
      isCurrent,
      createdAt,
      device: id,
      kind: "desktop",
      ipAddress: null,
    }) as unknown as AccountSession;
  it("keeps active ones, this device first, newest next", () => {
    const list = activeSessions([
      wire("old", "active", false, "2026-01-01"),
      wire("gone", "revoked", false, "2026-12-01"),
      wire("new", "active", false, "2026-06-01"),
      wire("me", "active", true, "2026-02-01"),
    ]);
    expect(list.map((s) => s.id)).toEqual(["me", "new", "old"]);
  });
  it("speaks in the viewer's days", () => {
    expect(whenVi(new Date(2026, 10, 30, 9, 5).toISOString(), NOW)).toBe(
      "hôm nay 09:05",
    );
    expect(whenVi(new Date(2026, 10, 29, 16, 20).toISOString(), NOW)).toBe(
      "hôm qua 16:20",
    );
    expect(whenVi(new Date(2026, 9, 1).toISOString(), NOW)).toBe("01/10/2026");
    expect(whenVi("nope", NOW)).toBe("");
    expect(
      sessionSubtitle(
        {
          ...wire(
            "x",
            "active",
            false,
            new Date(2026, 10, 30, 9, 5).toISOString(),
          ),
          kind: "phone",
          ipAddress: "1.2.3.4",
        },
        NOW,
      ),
    ).toBe("Điện thoại · đăng nhập hôm nay 09:05 · 1.2.3.4");
  });
});
