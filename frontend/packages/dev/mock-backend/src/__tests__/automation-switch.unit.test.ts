import { describe, expect, it } from "vitest";
import { createNotrelixClient } from "@notrelix/contracts";
import { defaultConfig } from "../config/mock-config";
import { mockIds } from "../state/mock-ids";
import { MockStore } from "../state/mock-store";
import { createMockFetch } from "../transport/create-mock-fetch";

const WORKSPACE = mockIds.workspaces.primary;
const root = `/workspaces/${WORKSPACE}/automations/switch`;

function setup() {
  const store = new MockStore({ ...defaultConfig });
  const client = createNotrelixClient({
    baseUrl: "http://localhost:8000/api/v1",
    fetchImpl: createMockFetch(store),
  });
  return client.api;
}

type Switch = { paused: boolean; version: number; pausedAt: string | null };

describe("Automation in the mock world: the pause-all switch", () => {
  it("starts running at version 0, pauses and resumes with the version it read, and refuses a stale one", async () => {
    const api = setup();
    const first = await api.get<Switch>(root);
    expect(first).toMatchObject({ paused: false, version: 0 });

    const paused = await api.post<Switch>(`${root}/pause`, {
      expectedVersion: 0,
    });
    expect(paused).toMatchObject({ paused: true, version: 1 });
    expect(paused.pausedAt).not.toBeNull();

    // Pausing again with the current version changes nothing.
    const again = await api.post<Switch>(`${root}/pause`, {
      expectedVersion: 1,
    });
    expect(again).toMatchObject({ paused: true, version: 1 });

    await expect(
      api.post(`${root}/resume`, { expectedVersion: 0 }),
    ).rejects.toMatchObject({ status: 412 });
    const resumed = await api.post<Switch>(`${root}/resume`, {
      expectedVersion: 1,
    });
    expect(resumed).toMatchObject({
      paused: false,
      version: 2,
      pausedAt: null,
    });
  });
});
