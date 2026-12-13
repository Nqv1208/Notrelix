import { describe, expect, it, vi } from "vitest";
import type { NotrelixClient } from "@notrelix/contracts";
import { createItemExtrasApi } from "../api/item-extras.api";

describe("The calendar links of an item", () => {
  it("reads the workspace route and keeps the conflict the server sent", async () => {
    const get = vi.fn(async () => [
      {
        integrationId: "cal-1",
        calendarId: "team@example.com",
        syncDirection: "Both",
        linked: true,
        providerDeleted: false,
        conflict: {
          providerTitle: "Renamed",
          providerDueDate: "2026-12-01T00:00:00Z",
          detectedAt: "2026-12-14T03:00:00Z",
        },
      },
      { syncDirection: "Push" },
    ]);
    const links = await createItemExtrasApi({
      api: { get },
    } as unknown as NotrelixClient).getCalendarLinks("ws-1", "item-1");

    expect(get).toHaveBeenCalledWith(
      "/workspaces/ws-1/calendar/items/item-1/links",
      expect.anything(),
    );
    expect(links).toEqual([
      {
        integrationId: "cal-1",
        calendarId: "team@example.com",
        direction: "Both",
        linked: true,
        providerDeleted: false,
        conflict: {
          providerTitle: "Renamed",
          providerDueDate: "2026-12-01T00:00:00Z",
          detectedAt: "2026-12-14T03:00:00Z",
        },
      },
    ]);
  });

  it("pushes with the binding named and answers a refusal by its rule code", async () => {
    const post = vi
      .fn()
      .mockResolvedValueOnce({})
      .mockRejectedValueOnce({
        ruleCode: "Integrations_Calendar_ItemNeedsDate",
      });
    const api = createItemExtrasApi({
      api: { post },
    } as unknown as NotrelixClient);

    await expect(
      api.pushToCalendar("ws-1", "item-1", "cal-1"),
    ).resolves.toEqual({
      ok: true,
    });
    expect(post).toHaveBeenCalledWith(
      "/workspaces/ws-1/calendar/items/item-1/push",
      { integrationId: "cal-1" },
      expect.objectContaining({ idempotencyKey: expect.any(String) }),
    );
    await expect(
      api.pushToCalendar("ws-1", "item-1", "cal-1"),
    ).resolves.toEqual({
      ok: false,
      reason: "Integrations_Calendar_ItemNeedsDate",
    });
  });

  it("reads a refusal as no link, because only people who manage integrations are told", async () => {
    const get = vi.fn(async () => {
      throw { kind: "forbidden", status: 403 };
    });
    await expect(
      createItemExtrasApi({
        api: { get },
      } as unknown as NotrelixClient).getCalendarLinks("ws-1", "item-1"),
    ).resolves.toEqual([]);
  });
});
