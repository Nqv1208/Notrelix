import { describe, expect, it } from "vitest";
import { createNotrelixClient } from "@notrelix/contracts";
import { createBillingApi } from "../../../../../apps/web/src/routes/workspaces/$workspaceId/billing/billing-api";
import type { BillingApiClient } from "../../../../../apps/web/src/routes/workspaces/$workspaceId/billing/billing-api";
import {
  defaultConfig,
  type MockPersona,
  type MockBusinessState,
} from "../config/mock-config";
import { MockStore } from "../state/mock-store";
import { mockIds } from "../state/mock-ids";
import { createMockFetch } from "../transport/create-mock-fetch";

const workspaceId = mockIds.workspaces.primary;
const OPERATION = "11111111-2222-4333-8444-555555555555";

const SECOND = "22222222-2222-4333-8444-555555555555";

function setup(persona: MockPersona = "owner", state?: MockBusinessState) {
  const store = new MockStore({
    ...defaultConfig,
    persona,
    ...(state ? { state } : {}),
  });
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

describe("canceling and keeping a subscription in the mock world", () => {
  const settle = async (
    api: ReturnType<typeof createBillingApi>,
    operationId: string,
  ) => {
    await api.operation(workspaceId, operationId);
    return api.operation(workspaceId, operationId);
  };

  it("ends the subscription with its period once the request settles, and keeps it on request", async () => {
    const { api } = setup();
    const before = await api.subscription(workspaceId);
    expect(before.cancellation).toMatchObject({
      canCancel: true,
      canResume: false,
    });

    await api.changeSubscription(
      workspaceId,
      OPERATION,
      "cancel",
      before.version,
    );
    expect(await api.subscription(workspaceId)).toMatchObject({
      cancelAtPeriodEnd: false,
      cancellation: { canCancel: false, pendingChange: "Cancel" },
    });
    expect((await settle(api, OPERATION)).status).toBe("Succeeded");
    const ending = await api.subscription(workspaceId);
    expect(ending).toMatchObject({
      cancelAtPeriodEnd: true,
      nextChange: { kind: "Cancels" },
      cancellation: { canResume: true, pendingChange: null },
    });

    await api.changeSubscription(workspaceId, SECOND, "resume", ending.version);
    await settle(api, SECOND);
    expect(await api.subscription(workspaceId)).toMatchObject({
      cancelAtPeriodEnd: false,
      nextChange: { kind: "Renews" },
    });
  });

  it("answers a repeat with the same request, and refuses the opposite one while it waits", async () => {
    const { api } = setup();
    const { version } = await api.subscription(workspaceId);
    const first = await api.changeSubscription(
      workspaceId,
      OPERATION,
      "cancel",
      version,
    );
    const again = await api.changeSubscription(
      workspaceId,
      SECOND,
      "cancel",
      version,
    );
    expect(again?.id).toBe(first?.id);
    await expect(
      api.changeSubscription(workspaceId, SECOND, "resume", version),
    ).rejects.toMatchObject({
      ruleCode: "billing.subscription.change-pending",
    });
  });

  it("does nothing when the subscription is already as asked, and refuses a version the person did not see", async () => {
    const { api } = setup();
    const { version } = await api.subscription(workspaceId);
    expect(
      await api.changeSubscription(workspaceId, OPERATION, "resume", version),
    ).toBeNull();
    await expect(
      api.changeSubscription(workspaceId, OPERATION, "cancel", version + 1),
    ).rejects.toMatchObject({ ruleCode: "billing.subscription.stale" });
  });

  it("has nothing to cancel on the Free plan, and refuses a member who does not own the account", async () => {
    const { api, store } = setup();
    store.billing.planCode = "free";
    const free = await api.subscription(workspaceId);
    expect(free.cancellation.canCancel).toBe(false);
    await expect(
      api.changeSubscription(workspaceId, OPERATION, "cancel", free.version),
    ).rejects.toMatchObject({ ruleCode: "billing.subscription.not-managed" });

    const { api: viewer } = setup("viewer");
    await expect(
      viewer.changeSubscription(workspaceId, OPERATION, "cancel", 1),
    ).rejects.toBeTruthy();
  });

  it("reports the overdue invoice with its grace until its payment settles", async () => {
    const { api } = setup("owner", "billing-past-due");
    const { status, overdue } = await api.subscription(workspaceId);
    expect(status).toBe("PastDue");
    expect(overdue).toMatchObject({
      restrictedFrom: "2026-10-20T00:00:00Z",
      newMembersRefused: false,
      invoice: { number: "HĐ-2026-0131", canPay: true },
      card: { last4: "4821", declined: true },
    });
    await api.payInvoice(workspaceId, overdue!.invoice!.id, OPERATION);
    await settle(api, OPERATION);
    expect(await api.subscription(workspaceId)).toMatchObject({
      status: "Active",
      overdue: null,
    });
  });
});
