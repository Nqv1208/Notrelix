import React from "react";
import { describe, expect, it } from "vitest";
import { NOTIFICATION_PREFERENCE_TYPES } from "@notrelix/features-notifications/core";
import { NotificationsSettingsScreen } from "../notifications-screen";
import {
  diffPreferences,
  setChannel,
  setQuiet,
  TIME_OPTIONS,
} from "../notifications-model";
import {
  byRole,
  fakeClient,
  httpError,
  isOn,
  mount,
  prefsWire,
  pressLabel,
  textOf,
  type Call,
} from "./harness";

const screen = () => <NotificationsSettingsScreen onBack={() => {}} />;
const PATH = "/profile/notification-preferences";
const patches = (calls: Call[]) => calls.filter((c) => c.method === "PATCH");

describe("notification preferences screen", () => {
  it("shows a skeleton while loading", async () => {
    const { client } = fakeClient({});
    const hang = {
      ...client,
      api: { ...client.api, get: () => new Promise(() => {}) },
    };
    const { root } = await mount(screen(), hang);
    expect(byRole(root, "progressbar")).toHaveLength(1);
  });

  it("offers a retry when the choices cannot be read", async () => {
    let fail = true;
    const { client } = fakeClient({
      [`GET ${PATH}`]: () => (fail ? httpError(500) : prefsWire()),
    });
    const { root } = await mount(screen(), client);
    expect(textOf(root)).toContain("Không tải được cài đặt thông báo");
    fail = false;
    await pressLabel(root, "Thử lại");
    expect(isOn(root, "Bạn được giao việc")).toBe(true);
  });

  it("draws the matrix: in-app and email per type, and the quiet hours", async () => {
    const { client } = fakeClient({ [`GET ${PATH}`]: prefsWire() });
    const { root } = await mount(screen(), client);
    expect(isOn(root, "Bạn được giao việc")).toBe(true);
    expect(isOn(root, "Bạn được giao việc (email)")).toBe(false);
    expect(isOn(root, "Tóm tắt hằng ngày (email)")).toBe(true);
    expect(isOn(root, "Tắt tiếng ban đêm")).toBe(false);
    const all = textOf(root);
    expect(all).toContain("Trong ứng dụng");
    expect(all).toContain("Giờ yên tĩnh");
    expect(all).toContain("21:00");
  });

  it("saves only the cell that changed, with the version it was read at", async () => {
    const { client, calls } = fakeClient({
      [`GET ${PATH}`]: prefsWire(),
      [`PATCH ${PATH}`]: ({ body }: Call) => ({
        ...prefsWire({ version: 4 }),
        rows: prefsWire().rows.map((r) =>
          r.type === "mention"
            ? { ...r, ...(body as { rows: object[] }).rows[0] }
            : r,
        ),
      }),
    });
    const { root } = await mount(screen(), client);
    await pressLabel(root, "Có người nhắc tên bạn (email)");
    expect(isOn(root, "Có người nhắc tên bạn (email)")).toBe(true);
    expect(patches(calls)).toHaveLength(1);
    expect(patches(calls)[0]!.body).toEqual({
      expectedVersion: 3,
      rows: [{ type: "mention", email: true }],
    });
  });

  it("chains quick toggles on the version the last save answered", async () => {
    let version = 3;
    const { client, calls } = fakeClient({
      [`GET ${PATH}`]: prefsWire(),
      [`PATCH ${PATH}`]: () => {
        version += 1;
        return prefsWire({ version });
      },
    });
    const { root } = await mount(screen(), client);
    await pressLabel(root, "Có yêu cầu duyệt");
    await pressLabel(root, "Việc sắp đến hạn");
    const sent = patches(calls).map(
      (c) => (c.body as { expectedVersion: number }).expectedVersion,
    );
    expect(sent[0]).toBe(3);
    expect(sent[1]).toBe(4);
  });

  it("puts the choice back and says so when a save fails", async () => {
    const { client } = fakeClient({
      [`GET ${PATH}`]: prefsWire(),
      [`PATCH ${PATH}`]: httpError(500),
    });
    const { root } = await mount(screen(), client);
    await pressLabel(root, "Bạn được giao việc");
    expect(isOn(root, "Bạn được giao việc")).toBe(true);
    expect(textOf(root)).toContain("Không lưu được");
  });

  it("reloads when another device saved first (412)", async () => {
    let reads = 0;
    const { client } = fakeClient({
      [`GET ${PATH}`]: () => prefsWire({ version: 3 + reads++ }),
      [`PATCH ${PATH}`]: httpError(412),
    });
    const { root } = await mount(screen(), client);
    await pressLabel(root, "Bạn được giao việc");
    expect(textOf(root)).toContain("Đã đổi ở nơi khác");
    expect(reads).toBeGreaterThan(1);
  });

  it("turns quiet hours on and picks a start time", async () => {
    const { client, calls } = fakeClient({
      [`GET ${PATH}`]: prefsWire(),
      [`PATCH ${PATH}`]: () => prefsWire({ version: 4 }),
    });
    const { root } = await mount(screen(), client);
    await pressLabel(root, "Tắt tiếng ban đêm");
    expect(patches(calls)[0]!.body).toEqual({
      expectedVersion: 3,
      rows: [],
      quietHours: {
        enabled: true,
        from: "21:00",
        to: "07:00",
        days: "weekdays",
      },
    });
    await pressLabel(root, "Từ, 21:00");
    await pressLabel(root, "22:30");
    const last = patches(calls).at(-1)!.body as {
      quietHours: { from: string };
    };
    expect(last.quietHours.from).toBe("22:30");
  });
});

describe("preferences model", () => {
  const base = {
    version: 7,
    rows: Object.fromEntries(
      NOTIFICATION_PREFERENCE_TYPES.map((t) => [
        t,
        { inApp: true, email: false },
      ]),
    ) as never,
    quietHours: {
      enabled: false,
      from: "21:00",
      to: "07:00",
      days: "weekdays" as const,
    },
    pausedUntil: null,
  };
  it("sends nothing when nothing changed", () => {
    expect(diffPreferences(base, base)).toBeNull();
  });
  it("sends the changed channel of the changed type and quotes the version", () => {
    const next = setChannel(base, "overdue", "email", true);
    expect(diffPreferences(base, next)).toEqual({
      expectedVersion: 7,
      rows: [{ type: "overdue", email: true }],
    });
  });
  it("sends quiet hours only when they changed", () => {
    const next = setQuiet(base, { enabled: true });
    expect(diffPreferences(base, next)?.quietHours?.enabled).toBe(true);
    expect(
      diffPreferences(base, setChannel(base, "mention", "inApp", false))
        ?.quietHours,
    ).toBeUndefined();
  });
  it("offers half-hour steps over the whole day", () => {
    expect(TIME_OPTIONS).toHaveLength(48);
    expect(TIME_OPTIONS[0]).toBe("00:00");
    expect(TIME_OPTIONS[47]).toBe("23:30");
  });
});
