import type { OperationResponse } from "@notrelix/contracts";
import type {
  BillingCapabilityDto,
  BillingSubscriptionDto,
  BillingCatalogDto,
  BillingCatalogPlanDto,
  BillingDowngradeDto,
  BillingInvoiceDetailDto,
  BillingInvoicesDto,
  BillingOverviewDto,
  BillingPaymentMethodDto,
  BillingPaymentMethodsDto,
  BillingPlansDto,
  BillingPurchaseDto,
  BillingSeatQuoteDto,
  BillingSeatSummaryDto,
} from "@notrelix/features-workspace/web";

/**
 * The calls behind the Plans and billing pages (gap `CTR-GAP-BILLING`, see
 * docs/superpowers/be-blockers-2026-10.md, "BE requirement from FE: Billing").
 * `api` is the runtime client; every call is quiet: the pages say what went
 * wrong themselves.
 */
export interface BillingApiClient {
  get<T>(url: string, options?: { skipGlobalErrorToast?: boolean }): Promise<T>;
  post<T>(
    url: string,
    body?: unknown,
    options?: { skipGlobalErrorToast?: boolean; idempotencyKey?: string },
  ): Promise<T>;
  put<T>(
    url: string,
    body?: unknown,
    options?: { skipGlobalErrorToast?: boolean },
  ): Promise<T>;
  delete<T>(
    url: string,
    options?: { skipGlobalErrorToast?: boolean },
  ): Promise<T>;
}

const QUIET = { skipGlobalErrorToast: true } as const;

const root = (workspaceId: string) =>
  `/workspaces/${encodeURIComponent(workspaceId)}`;
const billing = (workspaceId: string) => `${root(workspaceId)}/billing`;

type CapabilityRow = NonNullable<
  OperationResponse<"Billing.Capabilities.List">
>[number];

function toCapability(row: CapabilityRow): BillingCapabilityDto {
  return {
    code: row.code ?? "",
    isGranted: row.isGranted === true,
    isUnlimited: row.isUnlimited === true,
    limit: row.limit ?? null,
    used: row.used ?? 0,
    remaining: row.remaining ?? null,
  };
}

type PlanRow = NonNullable<OperationResponse<"Billing.Plan.Get">>;

type PlanDtoRow = NonNullable<PlanRow["currentPlan"]>;

/**
 * The plan the account is on and the catalog it is listed in. The platform operator changes the plan; the plan card and the
 * comparison read this one answer.
 */
export interface BillingPlanSummary {
  readonly currentCode: string;
  readonly currentName: string;
  readonly currentPriceAmount: number | null;
  readonly currentContractPriced: boolean;
  readonly catalog: BillingCatalogDto;
}

function toCatalogPlan(row: PlanDtoRow): BillingCatalogPlanDto {
  return {
    code: row.code ?? "",
    name: row.name ?? row.code ?? "",
    tier: row.tier ?? "",
    revision: row.revision ?? 1,
    price: {
      amount: row.price?.amount ?? 0,
      currency: row.price?.currency ?? "VND",
      period: row.price?.period ?? "Monthly",
    },
    contractPriced: row.contractPriced === true,
    limits: (row.limits ?? []).map((limit) => ({
      code: limit.code ?? "",
      isUnlimited: limit.isUnlimited === true,
      limit: limit.limit ?? null,
    })),
  };
}

function toPlanSummary(row: PlanRow): BillingPlanSummary {
  const current = toCatalogPlan(row.currentPlan ?? {});
  return {
    currentCode: current.code || "free",
    currentName: current.name || current.code || "free",
    currentPriceAmount: current.price.amount,
    currentContractPriced: current.contractPriced,
    catalog: {
      current,
      plans: (row.availablePlans ?? []).map(toCatalogPlan),
      salesRequestedAt: row.salesRequest?.requestedAt ?? null,
    },
  };
}

type SubscriptionRow = NonNullable<
  OperationResponse<"Billing.Subscription.Get">
>;

function toSubscription(row: SubscriptionRow): BillingSubscriptionDto {
  return {
    planCode: row.planCode ?? "free",
    planName: row.planName ?? row.planCode ?? "free",
    status: row.status ?? "Active",
    periodStart: row.periodStart ?? null,
    periodEnd: row.periodEnd ?? null,
    trialEndsAt: row.trialEndsAt ?? null,
    cancelAtPeriodEnd: row.cancelAtPeriodEnd === true,
    paymentFailing: row.paymentFailing === true,
    nextChange: row.nextChange
      ? { kind: row.nextChange.kind ?? "", at: row.nextChange.at ?? "" }
      : null,
    trialOffers: (row.trialOffers ?? []).map((offer) => ({
      planCode: offer.planCode ?? "",
      planName: offer.planName ?? offer.planCode ?? "",
      days: offer.days ?? 0,
    })),
  };
}

type OperationRow = NonNullable<OperationResponse<"Billing.Operation.Get">>;

/**
 * A checkout or portal operation. The provider call runs outside the request, so the answer to a click is the operation to
 * read until it settles; `url` is the provider's hosted page, present only on a succeeded operation whose link is fresh.
 */
export interface BillingOperationResult {
  readonly id: string;
  readonly status: "Pending" | "Succeeded" | "Failed" | "Unknown";
  readonly url: string | null;
  readonly errorCode: string | null;
}

function toOperation(row: OperationRow): BillingOperationResult {
  const status = row.status;
  return {
    id: row.id ?? "",
    status:
      status === "Succeeded" || status === "Failed" || status === "Unknown"
        ? status
        : "Pending",
    url: row.url ?? null,
    errorCode: row.errorCode ?? null,
  };
}

type PaymentMethodsRow = NonNullable<
  OperationResponse<"Billing.PaymentMethods.List">
>;

function toPaymentMethods(row: PaymentMethodsRow): BillingPaymentMethodsDto {
  const items = (row.items ?? []).map((item) => ({
    id: item.id ?? "",
    brand: item.brand ?? "",
    last4: item.last4 ?? "",
    expiryMonth: item.expiryMonth ?? 0,
    expiryYear: item.expiryYear ?? 0,
    isDefault: item.isDefault === true,
    warning: (item.warning as BillingPaymentMethodDto["warning"]) ?? "None",
    version: item.version ?? 0,
  }));
  return { items, canManage: row.canManage === true };
}

export function createBillingApi(api: BillingApiClient) {
  return {
    /** What the workspace's billing grants: the one Billing read the producer serves. */
    async capabilities(workspaceId: string): Promise<BillingCapabilityDto[]> {
      const rows = await api.get<CapabilityRow[]>(
        `${billing(workspaceId)}/capabilities`,
        QUIET,
      );
      return rows.map(toCapability);
    },
    /** The plan the account is on. */
    async plan(workspaceId: string): Promise<BillingPlanSummary> {
      const row = await api.get<PlanRow>(`${billing(workspaceId)}/plan`, QUIET);
      return toPlanSummary(row);
    },
    /** The subscription of the account: plan, status, period, next change and the trials it may start. */
    async subscription(workspaceId: string): Promise<BillingSubscriptionDto> {
      const row = await api.get<SubscriptionRow>(
        `${billing(workspaceId)}/subscription`,
        QUIET,
      );
      return toSubscription(row);
    },
    /** Starts the trial of a paid plan. One key per attempt: a retry of the same attempt returns the running trial. */
    startTrial(workspaceId: string, planCode: string, idempotencyKey: string) {
      return api.post<{
        planCode: string;
        planName: string;
        trialEndsAt: string;
      }>(
        `${billing(workspaceId)}/trial`,
        { planCode },
        { ...QUIET, idempotencyKey },
      );
    },
    overview(workspaceId: string) {
      return api.get<BillingOverviewDto>(billing(workspaceId), QUIET);
    },
    plans(workspaceId: string) {
      return api.get<BillingPlansDto>(`${billing(workspaceId)}/plans`, QUIET);
    },
    invoices(workspaceId: string) {
      return api.get<BillingInvoicesDto>(
        `${billing(workspaceId)}/invoices`,
        QUIET,
      );
    },
    invoice(workspaceId: string, invoiceId: string) {
      return api.get<BillingInvoiceDetailDto>(
        `${billing(workspaceId)}/invoices/${encodeURIComponent(invoiceId)}`,
        QUIET,
      );
    },
    invoicePdf(workspaceId: string, invoiceId: string) {
      return api.get<{ filename: string; downloadUrl: string }>(
        `${billing(workspaceId)}/invoices/${encodeURIComponent(invoiceId)}/pdf`,
        QUIET,
      );
    },
    payInvoice(workspaceId: string, invoiceId: string) {
      return api.post<BillingOverviewDto>(
        `${billing(workspaceId)}/invoices/${encodeURIComponent(invoiceId)}/pay`,
        {},
        { ...QUIET, idempotencyKey: crypto.randomUUID() },
      );
    },
    downgradePreview(workspaceId: string) {
      return api.get<BillingDowngradeDto>(
        `${billing(workspaceId)}/downgrade-preview`,
        QUIET,
      );
    },
    confirmDowngrade(workspaceId: string) {
      return api.post<BillingOverviewDto>(
        `${billing(workspaceId)}/downgrade`,
        { to: "pro" },
        { ...QUIET, idempotencyKey: crypto.randomUUID() },
      );
    },
    cancelDowngrade(workspaceId: string) {
      return api.delete<void>(`${billing(workspaceId)}/downgrade`, QUIET);
    },
    seatQuote(workspaceId: string, quantity: number) {
      return api.get<BillingSeatQuoteDto>(
        `${billing(workspaceId)}/seat-quote?quantity=${quantity}`,
        QUIET,
      );
    },
    buySeats(workspaceId: string, quantity: number, idempotencyKey: string) {
      return api.post<BillingPurchaseDto>(
        `${billing(workspaceId)}/seat-purchases`,
        { quantity },
        { ...QUIET, idempotencyKey },
      );
    },
    checkPurchase(workspaceId: string, purchaseId: string) {
      return api.post<BillingPurchaseDto>(
        `${billing(workspaceId)}/seat-purchases/${encodeURIComponent(purchaseId)}/check`,
        {},
        QUIET,
      );
    },
    contactSales(workspaceId: string) {
      return api.post<{ requestedAt: string; alreadyRequested?: boolean }>(
        `${billing(workspaceId)}/contact-sales`,
        {},
        { ...QUIET, idempotencyKey: crypto.randomUUID() },
      );
    },
    /** Accepts the checkout of a paid plan; the operation id is the idempotency key, so a repeat is the same operation. */
    async startCheckout(
      workspaceId: string,
      operationId: string,
      planCode: string,
    ): Promise<BillingOperationResult> {
      const row = await api.post<OperationRow>(
        `${billing(workspaceId)}/checkout`,
        { operationId, planCode },
        QUIET,
      );
      return toOperation(row);
    },
    /** Accepts the opening of the provider's billing portal. */
    async openPortal(
      workspaceId: string,
      operationId: string,
    ): Promise<BillingOperationResult> {
      const row = await api.post<OperationRow>(
        `${billing(workspaceId)}/portal`,
        { operationId },
        QUIET,
      );
      return toOperation(row);
    },
    /** The state of an operation of this account. */
    async operation(
      workspaceId: string,
      operationId: string,
    ): Promise<BillingOperationResult> {
      const row = await api.get<OperationRow>(
        `${billing(workspaceId)}/operations/${encodeURIComponent(operationId)}`,
        QUIET,
      );
      return toOperation(row);
    },
    /** The cards the account has on file, default first. A card is entered only on the provider's hosted page. */
    async paymentMethods(
      workspaceId: string,
    ): Promise<BillingPaymentMethodsDto> {
      return toPaymentMethods(
        await api.get<PaymentMethodsRow>(
          `${billing(workspaceId)}/payment-methods`,
          QUIET,
        ),
      );
    },
    /** The address of the provider's hosted page where a card is entered. It is for this person only and is kept nowhere. */
    startPaymentMethodSetup(workspaceId: string) {
      return api.post<{ url: string }>(
        `${billing(workspaceId)}/payment-methods/setups`,
        {},
        QUIET,
      );
    },
    /** Records the card of the setup the person returned from; the answer is the new list. The same setup again adds nothing. */
    async confirmPaymentMethodSetup(
      workspaceId: string,
      setupId: string,
    ): Promise<BillingPaymentMethodsDto> {
      return toPaymentMethods(
        await api.post<PaymentMethodsRow>(
          `${billing(workspaceId)}/payment-methods/setups/confirm`,
          { setupId },
          QUIET,
        ),
      );
    },
    setDefaultPaymentMethod(
      workspaceId: string,
      methodId: string,
      expectedVersion: number,
    ) {
      return api.put<void>(
        `${billing(workspaceId)}/payment-methods/${encodeURIComponent(methodId)}/default`,
        { expectedVersion },
        QUIET,
      );
    },
    removePaymentMethod(workspaceId: string, methodId: string) {
      return api.delete<void>(
        `${billing(workspaceId)}/payment-methods/${encodeURIComponent(methodId)}`,
        QUIET,
      );
    },
    seatSummary(workspaceId: string) {
      return api.get<BillingSeatSummaryDto>(
        `${root(workspaceId)}/seat-summary`,
        QUIET,
      );
    },
  };
}
