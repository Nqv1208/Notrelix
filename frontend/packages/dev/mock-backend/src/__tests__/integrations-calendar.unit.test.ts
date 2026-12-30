import { describe, expect, it } from "vitest";
import { createNotrelixClient } from "@notrelix/contracts";
import { defaultConfig } from "../config/mock-config";
import { mockIds } from "../state/mock-ids";
import { MockStore } from "../state/mock-store";
import { createMockFetch } from "../transport/create-mock-fetch";

const WORKSPACE = mockIds.workspaces.primary;
const calendar = `/workspaces/${WORKSPACE}/calendar`;

function setup() {
  const store = new MockStore({ ...defaultConfig });
  const connection = store.integrations.add(
    "google-calendar",
    "someone",
    "2026-12-06T03:00:00Z",
    null,
  );
  const client = createNotrelixClient({
    baseUrl: "http://localhost:8000/api/v1",
    fetchImpl: createMockFetch(store),
  });
  return { api: client.api, connection, store };
}

type Binding = {
  id: string;
  calendarId: string;
  syncDirection: string;
  syncStatus: string;
};

describe("Integrations in the mock world: the calendar link", () => {
  it("lists the provider calendars, links one, applies a repeat, syncs and unlinks", async () => {
    const { api, connection } = setup();

    const offered = await api.get<{ id: string }[]>(
      `${calendar}/connections/${connection.id}/calendars`,
    );
    expect(offered.length).toBeGreaterThan(0);

    const id = await api.post<string>(`${calendar}/connections`, {
      connectionId: connection.id,
      calendarId: offered[0]!.id,
      syncDirection: "Pull",
    });
    const again = await api.post<string>(`${calendar}/connections`, {
      connectionId: connection.id,
      calendarId: offered[1]!.id,
      syncDirection: "Both",
    });
    expect(again).toBe(id);

    const bindings = await api.get<Binding[]>(`${calendar}/integrations`);
    expect(bindings).toHaveLength(1);
    expect(bindings[0]).toMatchObject({
      calendarId: offered[1]!.id,
      syncDirection: "Both",
    });

    const run = await api.post<{ integrationId: string; syncStatus: string }>(
      `/calendar-integrations/${id}/sync`,
      {},
    );
    expect(run).toMatchObject({ integrationId: id, syncStatus: "syncing" });

    await api.delete(`/calendar-integrations/${id}`);
    expect(await api.get<Binding[]>(`${calendar}/integrations`)).toEqual([]);
  });

  it("refuses to sync a push-only link and a link without a direction", async () => {
    const { api, connection } = setup();
    const id = await api.post<string>(`${calendar}/connections`, {
      connectionId: connection.id,
      calendarId: "ketoan@minhan.vn",
      syncDirection: "Push",
    });

    await expect(
      api.post(`/calendar-integrations/${id}/sync`, {}),
    ).rejects.toMatchObject({ status: 422 });
    await expect(
      api.post(`${calendar}/connections`, {
        connectionId: connection.id,
        calendarId: "ketoan@minhan.vn",
      }),
    ).rejects.toMatchObject({ status: 422 });
  });

  it("tells an item's links, with the provider copy as the conflict, and lists the same conflict on the Calendar page", async () => {
    const { api, connection, store } = setup();
    const id = await api.post<string>(`${calendar}/connections`, {
      connectionId: connection.id,
      calendarId: "ketoan@minhan.vn",
      syncDirection: "Both",
    });
    const item = "00000000-0000-7000-8000-0000000000aa";
    // A Both binding could take the item, so it is offered; it does not hold it.
    expect(
      await api.get<unknown[]>(`${calendar}/items/${item}/links`),
    ).toMatchObject([{ linked: false }]);

    store.integrations.holdItem(id, item, {
      providerTitle: "Renamed at the provider",
      providerDueDate: "2026-12-01T00:00:00Z",
      detectedAt: "2026-12-14T03:00:00Z",
    });
    const links = await api.get<
      { integrationId: string; conflict: { providerTitle: string } | null }[]
    >(`${calendar}/items/${item}/links`);
    expect(links).toHaveLength(1);
    expect(links[0]).toMatchObject({
      integrationId: id,
      providerDeleted: false,
      conflict: { providerTitle: "Renamed at the provider" },
    });
    const listed = await api.get<{ conflicts: { itemId: string }[] }[]>(
      `${calendar}/integrations`,
    );
    expect(listed[0]!.conflicts.map((c) => c.itemId)).toEqual([item]);

    store.integrations.holdItem(id, item, null);
    expect(
      (
        await api.get<{ conflict: unknown }[]>(
          `${calendar}/items/${item}/links`,
        )
      )[0]!.conflict,
    ).toBeNull();
  });

  it("offers a push binding for an item it does not hold, and pushing makes the link and settles a conflict", async () => {
    const { api, connection, store } = setup();
    const both = await api.post<string>(`${calendar}/connections`, {
      connectionId: connection.id,
      calendarId: "ketoan@minhan.vn",
      syncDirection: "Both",
    });
    const card = store.getCards(
      store.getLists(mockIds.boards.roadmap)[0]!.id,
    )[0]!;
    const item = card.id;
    const links = () =>
      api.get<{ linked: boolean; conflict: unknown }[]>(
        `${calendar}/items/${item}/links`,
      );
    expect((await links())[0]).toMatchObject({ linked: false });

    card.dueAt = "2026-12-01T00:00:00Z";
    const pushed = await api.post<{ linked: boolean }>(
      `${calendar}/items/${item}/push`,
      { integrationId: both },
    );
    expect(pushed.linked).toBe(true);
    expect((await links())[0]).toMatchObject({ linked: true, conflict: null });

    store.integrations.holdItem(both, item, {
      providerTitle: "Renamed",
      providerDueDate: null,
      detectedAt: "2026-12-14T03:00:00Z",
    });
    await api.post(`${calendar}/items/${item}/push`, { integrationId: both });
    expect((await links())[0]).toMatchObject({ conflict: null });
  });

  it("refuses a push of an item without a due date and a push to a pull binding", async () => {
    const { api, connection, store } = setup();
    const id = await api.post<string>(`${calendar}/connections`, {
      connectionId: connection.id,
      calendarId: "ketoan@minhan.vn",
      syncDirection: "Both",
    });
    const card = store.getCards(
      store.getLists(mockIds.boards.roadmap)[0]!.id,
    )[0]!;
    card.dueAt = null;
    await expect(
      api.post(`${calendar}/items/${card.id}/push`, { integrationId: id }),
    ).rejects.toMatchObject({
      status: 422,
      ruleCode: "Integrations_Calendar_ItemNeedsDate",
    });

    const pull = setup();
    const pullId = await pull.api.post<string>(`${calendar}/connections`, {
      connectionId: pull.connection.id,
      calendarId: "ketoan@minhan.vn",
      syncDirection: "Pull",
    });
    await expect(
      pull.api.post(`${calendar}/items/${card.id}/push`, {
        integrationId: pullId,
      }),
    ).rejects.toMatchObject({ status: 422 });
    expect(
      await pull.api.get<unknown[]>(`${calendar}/items/${card.id}/links`),
    ).toEqual([]);
  });
});
