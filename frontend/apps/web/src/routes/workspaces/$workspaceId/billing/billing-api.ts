import type { OperationResponse } from "@notrelix/contracts";
import type {
  BillingCapabilityDto,
  BillingSubscriptionDto,
  BillingUsageDto,
  BillingCatalogDto,
  BillingCatalogPlanDto,
  BillingEndPreviewDto,
  BillingInvoiceDetailDto,
  BillingInvoiceRowDto,
  BillingOverdueDto,
  BillingOverviewDto,
  BillingInvoiceProfileDto,
  BillingInvoiceProfileFields,
  BillingPaymentMethodDto,
  BillingPaymentMethodsDto,
  BillingPlansDto,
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

type UsageRow = NonNullable<OperationResponse<"Billing.Usage.Get">>;

function toUsage(row: UsageRow): BillingUsageDto {
  return {
    periodStart: row.periodStart ?? "",
    runs: row.runs ?? 0,
    workspaces: (row.workspaces ?? []).map((part) => ({
      name: part.name ?? null,
      workspaceCount: part.workspaceCount ?? 1,
      used: part.used ?? 0,
      memberCount: part.memberCount ?? 0,
      storageBytes: part.storageBytes ?? 0,
    })),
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

type EndPreviewRow = NonNullable<
  OperationResponse<"Billing.Subscription.PreviewEnd">
>;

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
    version: row.version ?? 0,
    cancellation: {
      canManage: row.cancellation?.canManage === true,
      canCancel: row.cancellation?.canCancel === true,
      canResume: row.cancellation?.canResume === true,
      pendingChange:
        row.cancellation?.pendingChange === "Cancel" ||
        row.cancellation?.pendingChange === "Resume"
          ? row.cancellation.pendingChange
          : null,
    },
    overdue: row.overdue ? toOverdue(row.overdue) : null,
    downgrade: toDowngrade(row.downgrade),
    managers: (row.managers ?? []).map((manager) => ({
      userId: manager.userId ?? "",
      name: manager.name ?? "",
      isOwner: manager.isOwner === true,
      since: manager.since ?? null,
    })),
  };
}

function toPlanOption(
  row: NonNullable<
    NonNullable<SubscriptionRow["downgrade"]>["options"]
  >[number],
) {
  return {
    planCode: row.planCode ?? "",
    planName: row.planName ?? row.planCode ?? "",
    priceAmount: row.priceAmount ?? 0,
    currency: row.currency ?? "VND",
  };
}

function toDowngrade(
  row: SubscriptionRow["downgrade"] | undefined,
): BillingSubscriptionDto["downgrade"] {
  const pending = row?.pendingChange;
  return {
    options: (row?.options ?? []).map(toPlanOption),
    scheduled: row?.scheduled
      ? { ...toPlanOption(row.scheduled), at: row.scheduled.at ?? "" }
      : null,
    canCancel: row?.canCancel === true,
    pendingChange:
      pending === "Schedule" || pending === "Cancel" ? pending : null,
  };
}

function toOverdue(
  row: NonNullable<SubscriptionRow["overdue"]>,
): BillingOverdueDto {
  const { invoice, card } = row;
  return {
    restrictedFrom: row.restrictedFrom ?? null,
    newMembersRefused: row.newMembersRefused === true,
    invoice: invoice
      ? {
          id: invoice.id ?? "",
          number: invoice.number ?? "",
          issuedAt: invoice.issuedAt ?? "",
          dueAt: invoice.dueAt ?? null,
          total: invoice.total ?? 0,
          currency: invoice.currency ?? "VND",
          paymentPending: invoice.paymentPending === true,
          canPay: invoice.canPay === true,
        }
      : null,
    card: card
      ? {
          brand: card.brand ?? "",
          last4: card.last4 ?? "",
          declined: card.declined === true,
        }
      : null,
  };
}

type OperationRow = NonNullable<OperationResponse<"Billing.Operation.Get">>;
type SubscriptionChangeRow = NonNullable<
  OperationResponse<"Billing.Subscription.Cancel">
>;

/**
 * A checkout, portal, invoice payment or invoice document operation. The provider call runs outside the request, so the answer to a click is the operation to
 * read until it settles; `url` is the provider's hosted page, present only on a succeeded operation whose link is fresh. A
 * payment that succeeded without one was taken by the provider: the invoice says when it is paid.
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

type InvoicePageRow = NonNullable<OperationResponse<"Billing.Invoice.List">>;
type InvoiceRow = NonNullable<InvoicePageRow["items"]>[number];
type InvoiceDetailRow = NonNullable<OperationResponse<"Billing.Invoice.Get">>;

export interface BillingInvoicePage {
  readonly invoices: readonly BillingInvoiceRowDto[];
  readonly nextCursor: string | null;
}

function toInvoiceRow(row: InvoiceRow): BillingInvoiceRowDto {
  return {
    id: row.id ?? "",
    number: row.number ?? "",
    status: row.status ?? "Open",
    overdue: row.overdue === true,
    issuedAt: row.issuedAt ?? "",
    dueAt: row.dueAt ?? null,
    paidAt: row.paidAt ?? null,
    lastPaymentFailedAt: row.lastPaymentFailedAt ?? null,
    paymentPending: row.paymentPending === true,
    canPay: row.canPay === true,
    total: row.total ?? 0,
    currency: row.currency ?? "VND",
    description: row.description ?? null,
    periodStart: row.periodStart ?? null,
    periodEnd: row.periodEnd ?? null,
    lineCount: row.lineCount ?? 0,
  };
}

function toInvoiceDetail(row: InvoiceDetailRow): BillingInvoiceDetailDto {
  return {
    id: row.id ?? "",
    number: row.number ?? "",
    status: row.status ?? "Open",
    overdue: row.overdue === true,
    issuedAt: row.issuedAt ?? "",
    dueAt: row.dueAt ?? null,
    paidAt: row.paidAt ?? null,
    lastPaymentFailedAt: row.lastPaymentFailedAt ?? null,
    paymentPending: row.paymentPending === true,
    canPay: row.canPay === true,
    currency: row.currency ?? "VND",
    total: row.total ?? 0,
    amountDue: row.amountDue ?? 0,
    subtotal: row.subtotal ?? null,
    discount: row.discount ?? null,
    tax: row.tax ?? null,
    buyerName: row.buyerName ?? null,
    buyerTaxId: row.buyerTaxId ?? null,
    lines: (row.lines ?? []).map((line) => ({
      description: line.description ?? "",
      quantity: line.quantity ?? null,
      unitAmount: line.unitAmount ?? null,
      amount: line.amount ?? 0,
      periodStart: line.periodStart ?? null,
      periodEnd: line.periodEnd ?? null,
    })),
    linesTruncated: row.linesTruncated === true,
    creditedAmount: row.creditedAmount ?? 0,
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

type InvoiceProfileRow = NonNullable<
  OperationResponse<"Billing.InvoiceProfile.Get">
>;

function toInvoiceProfile(row: InvoiceProfileRow): BillingInvoiceProfileDto {
  const profile = row.profile
    ? {
        company: row.profile.company ?? "",
        taxId: row.profile.taxId ?? "",
        addressLine: row.profile.addressLine ?? "",
        city: row.profile.city ?? "",
        country: row.profile.country ?? "",
        billingEmail: row.profile.billingEmail ?? "",
      }
    : null;
  return {
    profile,
    version: row.version ?? 0,
    canManage: row.canManage === true,
  };
}

export type SubscriptionChange =
  "cancel" | "resume" | "downgrade" | "downgrade/cancel";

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
    /** This month's successful automation runs, split over workspaces. */
    async usage(workspaceId: string): Promise<BillingUsageDto> {
      return toUsage(
        await api.get<UsageRow>(`${billing(workspaceId)}/usage`, QUIET),
      );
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
    /** Whom to ask about billing from this workspace; read by anyone but a Guest. */
    async managers(
      workspaceId: string,
    ): Promise<BillingSubscriptionDto["managers"]> {
      return api.get<BillingSubscriptionDto["managers"]>(
        `${billing(workspaceId)}/managers`,
        QUIET,
      );
    },
    /** What will not fit when the paid plan ends, or after a move to the lower plan named. Changes nothing. */
    async endPreview(
      workspaceId: string,
      planCode?: string,
    ): Promise<BillingEndPreviewDto> {
      const query = planCode ? `?planCode=${encodeURIComponent(planCode)}` : "";
      const row = await api.get<EndPreviewRow>(
        `${billing(workspaceId)}/subscription/end-preview${query}`,
        QUIET,
      );
      return {
        planName: row.planName ?? row.planCode ?? "",
        effects: (row.effects ?? []).map((effect) => ({
          code: effect.code ?? "",
          limit: effect.isIncluded === false ? null : (effect.limit ?? null),
          used: effect.used ?? 0,
          ...(effect.items && {
            items: {
              names: effect.items.names ?? [],
              more: effect.items.more ?? 0,
              hidden: effect.items.hidden ?? 0,
            },
          }),
        })),
      };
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
    /** The issued invoices of the account, newest first; `cursor` is the `nextCursor` of the page before. */
    async invoices(
      workspaceId: string,
      cursor?: string | null,
    ): Promise<BillingInvoicePage> {
      const query = cursor ? `?cursor=${encodeURIComponent(cursor)}` : "";
      const page = await api.get<InvoicePageRow>(
        `${billing(workspaceId)}/invoices${query}`,
        QUIET,
      );
      return {
        invoices: (page.items ?? []).map(toInvoiceRow),
        nextCursor: page.nextCursor ?? null,
      };
    },
    async invoice(
      workspaceId: string,
      invoiceId: string,
    ): Promise<BillingInvoiceDetailDto> {
      const row = await api.get<InvoiceDetailRow>(
        `${billing(workspaceId)}/invoices/${encodeURIComponent(invoiceId)}`,
        QUIET,
      );
      return toInvoiceDetail(row);
    },
    /** Accepts one payment attempt; a second click while one is pending answers with that attempt. */
    async payInvoice(
      workspaceId: string,
      invoiceId: string,
      operationId: string,
    ): Promise<BillingOperationResult> {
      const row = await api.post<OperationRow>(
        `${billing(workspaceId)}/invoices/${encodeURIComponent(invoiceId)}/payments`,
        { operationId },
        QUIET,
      );
      return toOperation(row);
    },
    /** Asks for a short-lived link to the invoice's document. */
    async requestInvoiceDocument(
      workspaceId: string,
      invoiceId: string,
      operationId: string,
    ): Promise<BillingOperationResult> {
      const row = await api.post<OperationRow>(
        `${billing(workspaceId)}/invoices/${encodeURIComponent(invoiceId)}/document`,
        { operationId },
        QUIET,
      );
      return toOperation(row);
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
    /**
     * Asks the provider to end the subscription when its period ends (`cancel`) or to take that back (`resume`), or to move it to
     * a lower plan then (`downgrade`, with the plan) or not after all (`downgrade/cancel`). The answer is the operation to read,
     * or `null` when the subscription is already as asked.
     */
    async changeSubscription(
      workspaceId: string,
      operationId: string,
      change: SubscriptionChange,
      expectedVersion: number,
      planCode?: string,
    ): Promise<BillingOperationResult | null> {
      const row = await api.post<SubscriptionChangeRow>(
        `${billing(workspaceId)}/subscription/${change}`,
        { operationId, expectedVersion, ...(planCode && { planCode }) },
        QUIET,
      );
      return row.operation ? toOperation(row.operation) : null;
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
    /** The buyer details printed on invoices. */
    async invoiceProfile(
      workspaceId: string,
    ): Promise<BillingInvoiceProfileDto> {
      return toInvoiceProfile(
        await api.get<InvoiceProfileRow>(
          `${billing(workspaceId)}/invoice-profile`,
          QUIET,
        ),
      );
    },
    saveInvoiceProfile(
      workspaceId: string,
      fields: BillingInvoiceProfileFields,
      expectedVersion: number,
    ) {
      return api.put<void>(
        `${billing(workspaceId)}/invoice-profile`,
        { ...fields, expectedVersion },
        QUIET,
      );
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
