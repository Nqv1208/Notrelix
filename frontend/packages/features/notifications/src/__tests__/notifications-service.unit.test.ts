import { describe, expect, it, vi } from "vitest";
import {
  createNotificationsService,
  type NotificationsApiClient,
  type NotificationsEndpoints,
} from "../core/api/notifications.service";
import { endpoints as contractEndpoints } from "@notrelix/contracts";

const endpoints: NotificationsEndpoints = {
  notifications: {
    list: "/notifications",
    read: (id) => `/notifications/${id}/read`,
    readAll: (workspaceId) => `/workspaces/${workspaceId}/inbox/read-all`,
    preferences: "/profile/notification-preferences",
  },
};

function clientWithPost() {
  const post = vi.fn(async () => undefined);
  const api = {
    get: vi.fn(),
    post,
    put: vi.fn(),
    patch: vi.fn(),
    delete: vi.fn(),
  } as unknown as NotificationsApiClient;
  return { api, post };
}

describe("notifications service markAllAsRead", () => {
  it("posts to the workspace Inbox read-all route the backend serves", async () => {
    const { api, post } = clientWithPost();

    await createNotificationsService(api, endpoints).markAllAsRead("ws-1");

    expect(post).toHaveBeenCalledWith("/workspaces/ws-1/inbox/read-all", {});
  });

  it("never posts to the account-level /notifications/read-all route, which the backend does not have", async () => {
    const { api, post } = clientWithPost();

    await createNotificationsService(api, endpoints).markAllAsRead("ws-1");

    expect(post).not.toHaveBeenCalledWith("/notifications/read-all", {});
  });

  it("the shared contract names the same workspace Inbox route", () => {
    expect(contractEndpoints.notifications.readAll("ws-1")).toBe(
      "/workspaces/ws-1/inbox/read-all",
    );
  });
});

describe("notifications service quiet hours (UC-COL-G13)", () => {
  it("reads quiet hours from the preferences and falls back to off, 21:00 to 07:00 on weekdays", async () => {
    const get = vi
      .fn()
      .mockResolvedValueOnce({
        version: 2,
        rows: [],
        quietHours: {
          enabled: true,
          from: "22:00",
          to: "06:30",
          days: "every-day",
        },
      })
      .mockResolvedValueOnce({ version: 0, rows: [] });
    const api = {
      get,
      post: vi.fn(),
      put: vi.fn(),
      patch: vi.fn(),
      delete: vi.fn(),
    } as unknown as NotificationsApiClient;
    const service = createNotificationsService(api, endpoints);

    expect((await service.getPreferences()).quietHours).toEqual({
      enabled: true,
      from: "22:00",
      to: "06:30",
      days: "every-day",
    });
    expect((await service.getPreferences()).quietHours).toEqual({
      enabled: false,
      from: "21:00",
      to: "07:00",
      days: "weekdays",
    });
  });

  it("sends quiet hours with the version on the preferences route", async () => {
    const patch = vi.fn(async () => ({ version: 1, rows: [] }));
    const api = {
      get: vi.fn(),
      post: vi.fn(),
      put: vi.fn(),
      patch,
      delete: vi.fn(),
    } as unknown as NotificationsApiClient;
    const quietHours = {
      enabled: true,
      from: "21:00",
      to: "07:00",
      days: "weekdays",
    } as const;

    await createNotificationsService(api, endpoints).updatePreferences({
      expectedVersion: 0,
      rows: [],
      quietHours,
    });

    expect(patch).toHaveBeenCalledWith("/profile/notification-preferences", {
      expectedVersion: 0,
      rows: [],
      quietHours,
    });
  });
  it("reads a pause as pausedUntil and sends it as pause.until, null clearing it (UC-COL-G13)", async () => {
    const until = "2026-12-06T09:00:00Z";
    const patch = vi.fn(async () => ({
      version: 2,
      rows: [],
      pausedUntil: until,
    }));
    const get = vi
      .fn()
      .mockResolvedValueOnce({ version: 1, rows: [], pausedUntil: until });
    const api = {
      get,
      post: vi.fn(),
      put: vi.fn(),
      patch,
      delete: vi.fn(),
    } as unknown as NotificationsApiClient;
    const service = createNotificationsService(api, endpoints);

    expect((await service.getPreferences()).pausedUntil).toBe(until);
    expect(
      (
        await service.updatePreferences({
          expectedVersion: 1,
          rows: [],
          pause: { until: null },
        })
      ).pausedUntil,
    ).toBe(until);
    expect(patch).toHaveBeenCalledWith("/profile/notification-preferences", {
      expectedVersion: 1,
      rows: [],
      pause: { until: null },
    });
  });
});
