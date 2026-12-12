import { describe, expect, it } from "vitest";
import { createNotrelixClient } from "@notrelix/contracts";
import { createBillingApi } from "../../../../../apps/web/src/routes/workspaces/$workspaceId/billing/billing-api";
import type { BillingApiClient } from "../../../../../apps/web/src/routes/workspaces/$workspaceId/billing/billing-api";
import { defaultConfig, type MockPersona } from "../config/mock-config";
import { MockStore } from "../state/mock-store";
import { mockIds } from "../state/mock-ids";
import { createMockFetch } from "../transport/create-mock-fetch";

const workspaceId = mockIds.workspaces.primary;
const OPERATION = "11111111-2222-4333-8444-555555555555";

function setup(persona: MockPersona = "owner") {
  const store = new MockStore({ ...defaultConfig, persona });
  const client = createNotrelixClient({
    baseUrl: "http://localhost:8000/api/v1",
    fetchImpl: createMockFetch(store),
  });
  return {
    store,
    api: createBillingApi(client.api as unknown as BillingApiClient),
  };
}

describe("billing checkout and portal operations in the mock world", () => {
  it("accepts a checkout as pending and settles it with the hosted page on a later read", async () => {
    const { api, store } = setup();
    store.billing.planCode = "free";

    const accepted = await api.startCheckout(workspaceId, OPERATION, "pro");
    expect(accepted).toMatchObject({
      id: OPERATION,
      status: "Pending",
      url: null,
    });

    expect(await api.operation(workspaceId, OPERATION)).toMatchObject({
      status: "Pending",
      url: null,
    });
    const settled = await api.operation(workspaceId, OPERATION);
    expect(settled.status).toBe("Succeeded");
    expect(settled.url).toBe("https://checkout.stripe.com/c/pay/cs_test_mock");
  });

  it("answers a repeat and a second click with the same operation", async () => {
    const { api, store } = setup();
    store.billing.planCode = "free";

    await api.startCheckout(workspaceId, OPERATION, "pro");
    const repeat = await api.startCheckout(workspaceId, OPERATION, "pro");
    const secondClick = await api.startCheckout(
      workspaceId,
      "99999999-2222-4333-8444-555555555555",
      "pro",
    );

    expect(repeat.id).toBe(OPERATION);
    expect(secondClick.id).toBe(OPERATION);
    expect(store.billing.operations.size).toBe(1);
  });

  it("refuses a checkout for a subscribed account and a portal for an account with no customer", async () => {
    const { api, store } = setup();
    await expect(
      api.startCheckout(workspaceId, OPERATION, "pro"),
    ).rejects.toMatchObject({
      ruleCode: "billing.operation.already-subscribed",
    });

    store.billing.planCode = "free";
    await expect(api.openPortal(workspaceId, OPERATION)).rejects.toMatchObject({
      ruleCode: "billing.operation.no-customer",
    });
  });

  it("opens the portal for a paid account, and closes both to a member who does not own the account", async () => {
    const { api } = setup();
    await api.openPortal(workspaceId, OPERATION);
    await api.operation(workspaceId, OPERATION);
    const settled = await api.operation(workspaceId, OPERATION);
    expect(settled.url).toBe("https://billing.stripe.com/p/session/test_mock");

    const { api: viewer } = setup("viewer");
    await expect(
      viewer.openPortal(workspaceId, OPERATION),
    ).rejects.toBeTruthy();
    await expect(viewer.operation(workspaceId, OPERATION)).rejects.toBeTruthy();
  });

  it("does not find an operation that was never accepted", async () => {
    const { api } = setup();
    await expect(api.operation(workspaceId, OPERATION)).rejects.toBeTruthy();
  });
});
