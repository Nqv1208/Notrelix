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

type Connection = { id: string; version: number; targetUrl: string };

describe("Integrations in the mock world: changing a webhook address", () => {
  it("moves the address and the version, keeps the same address a no-op, and refuses a stale version, a bad address and a taken one", async () => {
    const api = setup();
    const first = await api.post<{ connection: Connection }>(
      `${root}/webhooks`,
      { url: "https://hooks.example.test/one" },
      key(),
    );
    await api.post(
      `${root}/webhooks`,
      { url: "https://hooks.example.test/two" },
      key(),
    );
    const { id, version } = first.connection;
    const address = `${root}/${id}/webhook-address`;

    const same = await api.put<Connection>(address, {
      url: "https://hooks.example.test/one",
      expectedVersion: version,
    });
    expect(same.version).toBe(version);

    const moved = await api.put<Connection>(address, {
      url: "https://hooks.example.test/three",
      expectedVersion: version,
    });
    expect(moved.targetUrl).toBe("https://hooks.example.test/three");
    expect(moved.version).toBe(version + 1);

    await expect(
      api.put(address, {
        url: "https://hooks.example.test/four",
        expectedVersion: version,
      }),
    ).rejects.toMatchObject({ status: 412 });
    await expect(
      api.put(address, {
        url: "http://insecure.example.test",
        expectedVersion: moved.version,
      }),
    ).rejects.toMatchObject({ status: 422 });
    await expect(
      api.put(address, {
        url: "https://hooks.example.test/two",
        expectedVersion: moved.version,
      }),
    ).rejects.toMatchObject({ status: 409 });
  });
});
