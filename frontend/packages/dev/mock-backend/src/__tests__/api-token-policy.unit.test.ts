import { describe, expect, it } from "vitest";
import { defaultConfig, type MockPersona } from "../config/mock-config";
import { MockStore } from "../state/mock-store";
import { mockIds } from "../state/mock-ids";
import { createMockFetch } from "../transport/create-mock-fetch";

const workspaceId = mockIds.workspaces.primary;

async function put(
  persona: MockPersona,
  store: MockStore,
  days: number | null,
) {
  const version = store.getWorkspaceVersion(workspaceId);
  return createMockFetch(store)(
    `http://localhost:8000/api/v1/workspaces/${workspaceId}/settings/api-token-policy`,
    {
      method: "PUT",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ maxLifetimeDays: days, expectedVersion: version }),
    },
  );
}

describe("the API token policy in the mock world", () => {
  it("lets the Owner set the cap, and the settings read returns it", async () => {
    const store = new MockStore({ ...defaultConfig, persona: "owner" });
    expect((await put("owner", store, 90)).status).toBe(204);
    expect(
      store.getWorkspaceSettings(workspaceId).apiTokenMaxLifetimeDays,
    ).toBe(90);
    expect((await put("owner", store, null)).status).toBe(204);
    expect(
      store.getWorkspaceSettings(workspaceId).apiTokenMaxLifetimeDays,
    ).toBeNull();
  });

  it("refuses a cap outside 1 to 365 days, and refuses an Admin", async () => {
    const owner = new MockStore({ ...defaultConfig, persona: "owner" });
    expect((await put("owner", owner, 366)).status).toBe(422);
    const admin = new MockStore({ ...defaultConfig, persona: "admin" });
    expect((await put("admin", admin, 90)).status).toBe(403);
  });
});
