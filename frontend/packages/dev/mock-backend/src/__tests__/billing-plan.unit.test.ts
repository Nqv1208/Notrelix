import { describe, expect, it } from "vitest";
import { createNotrelixClient } from "@notrelix/contracts";
import { createBillingApi } from "../../../../../apps/web/src/routes/workspaces/$workspaceId/billing/billing-api";
import type { BillingApiClient } from "../../../../../apps/web/src/routes/workspaces/$workspaceId/billing/billing-api";
import { defaultConfig, type MockPersona } from "../config/mock-config";
import { MockStore } from "../state/mock-store";
import { mockIds } from "../state/mock-ids";
import { createMockFetch } from "../transport/create-mock-fetch";

const workspaceId = mockIds.workspaces.primary;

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

describe("billing plan and limits in the mock world", () => {
  it("reports the Pro plan and every capability with its limit and use", async () => {
    const { api } = setup();
    const plan = await api.plan(workspaceId);
    expect(plan.currentCode).toBe("pro");
    expect(plan.currentName).toBe("Pro");

    const capabilities = await api.capabilities(workspaceId);
    expect(capabilities.map((c) => c.code)).toEqual([
      "AUTOMATION_RULE",
      "MEMBER_SEAT",
      "GUEST_SEAT",
      "STORAGE_GB",
    ]);
    expect(capabilities.find((c) => c.code === "MEMBER_SEAT")).toMatchObject({
      limit: 500,
      isUnlimited: false,
    });
  });

  it("follows the plan the operator set for the account", async () => {
    const { api, store } = setup();
    store.billing.planCode = "enterprise";
    const seats = (await api.capabilities(workspaceId)).find(
      (c) => c.code === "MEMBER_SEAT",
    );
    expect(seats).toMatchObject({ isUnlimited: true, limit: null });

    store.billing.planCode = "free";
    const free = (await api.capabilities(workspaceId)).find(
      (c) => c.code === "AUTOMATION_RULE",
    );
    expect(free?.limit).toBe(5);
  });

  it("closes the plan to a member who does not manage the workspace", async () => {
    const { api } = setup("viewer");
    await expect(api.plan(workspaceId)).rejects.toMatchObject({
      kind: "forbidden",
    });
  });
  it("serves the catalog with tier, revision and price, and keeps the plan read to the Owner like the producer", async () => {
    const { api } = setup();
    const plan = await api.plan(workspaceId);
    expect(plan.currentPriceAmount).toBe(89_000);
    expect(plan.catalog.plans.map((p) => p.code)).toEqual([
      "free",
      "pro",
      "enterprise",
    ]);
    expect(plan.catalog.plans[2]).toMatchObject({
      tier: "Enterprise",
      contractPriced: true,
    });
    expect(plan.catalog.salesRequestedAt).toBeNull();

    const { api: adminApi } = setup("admin");
    await expect(adminApi.plan(workspaceId)).rejects.toMatchObject({
      kind: "forbidden",
    });
  });

  it("stores one contact-sales request: a repeat returns it, an Admin is refused", async () => {
    const { api } = setup();
    const first = await api.contactSales(workspaceId);
    const again = await api.contactSales(workspaceId);
    expect(first.alreadyRequested).toBe(false);
    expect(again).toEqual({
      requestedAt: first.requestedAt,
      alreadyRequested: true,
    });
    expect((await api.plan(workspaceId)).catalog.salesRequestedAt).toBe(
      first.requestedAt,
    );

    const { api: adminApi } = setup("admin");
    await expect(adminApi.contactSales(workspaceId)).rejects.toMatchObject({
      kind: "forbidden",
    });
  });
});

describe("payment methods in the mock world", () => {
  it("lists the seeded Visa as the default and adds a confirmed card once", async () => {
    const { api } = setup();
    const { items: first, canManage } = await api.paymentMethods(workspaceId);
    expect(canManage).toBe(true);
    expect(first).toHaveLength(1);
    expect(first[0]).toMatchObject({
      brand: "visa",
      last4: "4821",
      isDefault: true,
      warning: "None",
    });

    const { url } = await api.startPaymentMethodSetup(workspaceId);
    const setupId = new URL(url, "http://localhost").searchParams.get("setup")!;
    const { items: added } = await api.confirmPaymentMethodSetup(
      workspaceId,
      setupId,
    );
    const again = await api.confirmPaymentMethodSetup(workspaceId, setupId);
    expect(added).toHaveLength(2);
    expect(again.items).toEqual(added);
    expect(added.filter((m) => m.isDefault)).toHaveLength(1);
  });

  it("keeps one default, refuses the last card of a paid plan and lets a Free account remove it", async () => {
    const { api, store } = setup();
    const { url } = await api.startPaymentMethodSetup(workspaceId);
    const setupId = new URL(url, "http://localhost").searchParams.get("setup")!;
    const {
      items: [visa, card],
    } = await api.confirmPaymentMethodSetup(workspaceId, setupId);

    await api.setDefaultPaymentMethod(workspaceId, card!.id, card!.version);
    const after = await api.paymentMethods(workspaceId);
    expect(after.items.filter((m) => m.isDefault).map((m) => m.id)).toEqual([
      card!.id,
    ]);
    await expect(
      api.setDefaultPaymentMethod(workspaceId, visa!.id, 99),
    ).rejects.toMatchObject({ ruleCode: "billing.payment-methods.conflict" });

    await api.removePaymentMethod(workspaceId, visa!.id);
    await expect(
      api.removePaymentMethod(workspaceId, card!.id),
    ).rejects.toMatchObject({ ruleCode: "billing.payment-methods.last-paid" });

    store.billing.planCode = "free";
    await api.removePaymentMethod(workspaceId, card!.id);
    expect((await api.paymentMethods(workspaceId)).items).toEqual([]);
  });

  it("warns when the default card expires next month, and closes the list to a non-Owner", async () => {
    const { api, store } = setup();
    store.billing.paymentMethods[0] = {
      ...store.billing.paymentMethods[0]!,
      expiryMonth: 11,
      expiryYear: 2026,
    };
    // The mock clock stands at 2026-10-12; the card expires next month.
    const {
      items: [method],
    } = await api.paymentMethods(workspaceId);
    expect(method!.warning).toBe("ExpiringSoon");

    const { api: adminApi } = setup("admin");
    await expect(adminApi.paymentMethods(workspaceId)).rejects.toMatchObject({
      kind: "forbidden",
    });
  });
});
