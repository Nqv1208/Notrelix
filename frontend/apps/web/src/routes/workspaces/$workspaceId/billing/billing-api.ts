import type { OperationResponse } from "@notrelix/contracts";
import type {
  BillingCapabilityDto,
  BillingCatalogDto,
  BillingCatalogPlanDto,
  BillingDowngradeDto,
  BillingInvoiceDetailDto,
  BillingInvoicesDto,
  BillingOverviewDto,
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
    seatSummary(workspaceId: string) {
      return api.get<BillingSeatSummaryDto>(
        `${root(workspaceId)}/seat-summary`,
        QUIET,
      );
    },
  };
}
