import { describe, expect, it } from "vitest";
import { createNotrelixClient } from "@notrelix/contracts";
import { defaultConfig } from "../config/mock-config";
import { mockIds } from "../state/mock-ids";
import { MockStore } from "../state/mock-store";
import { createMockFetch } from "../transport/create-mock-fetch";

const root = `/workspaces/${mockIds.workspaces.primary}/integrations`;
const key = () => ({ headers: { "Idempotency-Key": crypto.randomUUID() } });

function setup(plan: "free" | "pro") {
  const store = new MockStore({ ...defaultConfig });
  store.billing.planCode = plan;
  const api = createNotrelixClient({
    baseUrl: "http://localhost:8000/api/v1",
    fetchImpl: createMockFetch(store),
  }).api;
  return api;
}

const webhook = (api: ReturnType<typeof setup>, n: number) =>
  api.post(
    `${root}/webhooks`,
    { url: `https://hooks.example.test/${n}` },
    key(),
  );

describe("Integrations in the mock world: the plan's connection limit", () => {
  it("refuses a connection past the Free limit with the plan limit code, for a webhook and a provider alike", async () => {
    const api = setup("free");
    for (const n of [1, 2, 3]) await webhook(api, n);
    await expect(api.get(root)).resolves.toMatchObject({ hasRoom: false });

    await expect(webhook(api, 4)).rejects.toMatchObject({
      status: 422,
      details: { errorCode: "plan.limit_reached" },
    });
    await expect(api.get(`${root}/slack/authorize`)).rejects.toMatchObject({
      status: 422,
      details: { errorCode: "plan.limit_reached" },
    });
  });

  it("lets a provider already connected be reauthorized on a full plan", async () => {
    const api = setup("free");
    await api.get(`${root}/slack/authorize`);
    for (const n of [1, 2]) await webhook(api, n);

    await expect(api.get(`${root}/slack/authorize`)).resolves.toBeTruthy();
  });

  it("holds more connections on Pro", async () => {
    const api = setup("pro");
    for (const n of [1, 2, 3, 4]) await webhook(api, n);
    await expect(api.get(root)).resolves.toMatchObject({ hasRoom: true });
  });
});
