import { describe, expect, it } from "vitest";
import { createNotrelixClient } from "@notrelix/contracts";
import { defaultConfig } from "../config/mock-config";
import { mockIds } from "../state/mock-ids";
import { MockStore } from "../state/mock-store";
import { createMockFetch } from "../transport/create-mock-fetch";

const WORKSPACE = mockIds.workspaces.primary;
const root = `/workspaces/${WORKSPACE}/integrations`;

function setup() {
  const store = new MockStore({ ...defaultConfig });
  const client = createNotrelixClient({
    baseUrl: "http://localhost:8000/api/v1",
    fetchImpl: createMockFetch(store),
  });
  return client.api;
}

const key = () => ({ headers: { "Idempotency-Key": crypto.randomUUID() } });

type Connection = { id: string; version: number };

describe("Integrations in the mock world: regenerating a webhook secret", () => {
  it("shows the new secret once, moves the version, and refuses a repeat with the version it already used", async () => {
    const api = setup();
    const created = await api.post<{ connection: Connection }>(
      `${root}/webhooks`,
      { url: "https://hooks.example.test/in" },
      key(),
    );
    const { id, version } = created.connection;
    expect(version).toBe(1);

    const regenerated = await api.post<{
      connection: Connection;
      signingSecret: string;
    }>(`${root}/${id}/secret`, { expectedVersion: version });
    expect(regenerated.signingSecret).toMatch(/^whsec_/);
    expect(regenerated.connection.version).toBe(version + 1);

    await expect(
      api.post(`${root}/${id}/secret`, { expectedVersion: version }),
    ).rejects.toMatchObject({ status: 412 });
  });
});
