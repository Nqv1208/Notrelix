import { describe, expect, it } from "vitest";
import { createNotrelixClient } from "@notrelix/contracts";
import { defaultConfig } from "../config/mock-config";
import { mockIds } from "../state/mock-ids";
import { MockStore } from "../state/mock-store";
import { createMockFetch } from "../transport/create-mock-fetch";

const root = `/workspaces/${mockIds.workspaces.primary}/integrations`;

function setup() {
  const store = new MockStore({ ...defaultConfig });
  return createNotrelixClient({
    baseUrl: "http://localhost:8000/api/v1",
    fetchImpl: createMockFetch(store),
  }).api;
}

describe("Integrations in the mock world: planned providers", () => {
  it("lists them as coming soon and refuses to start an authorization for each", async () => {
    const api = setup();
    const overview = await api.get<{
      catalog: { provider: string; comingSoon?: boolean }[];
    }>(root);
    const planned = overview.catalog
      .filter((entry) => entry.comingSoon)
      .map((entry) => entry.provider);
    expect(planned).toEqual([
      "microsoft-onedrive-sharepoint",
      "microsoft-teams",
      "power-bi",
    ]);
    for (const provider of planned)
      await expect(
        api.get(`${root}/${provider}/authorize`),
      ).rejects.toMatchObject({ status: 422 });
  });
});
