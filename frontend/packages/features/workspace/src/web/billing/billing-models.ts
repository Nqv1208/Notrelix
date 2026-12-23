import type { MarkToneId } from "../../core/model/navigation";
import type { ReportFormatters } from "../reports/reports-format";
import { dayLabel, timeLabel } from "../reports/reports-format";

/** What the Billing surfaces read (gap `CTR-GAP-BILLING`): money is whole VND, days are `YYYY-MM-DD`. */
export type BillingPlanTier = "free" | "pro" | "business" | "enterprise";
export type BillingInvoiceStatus = "paid" | "overdue";
export type BillingInvoiceKind = "plan-year" | "seats-added";

export interface BillingManagerDto {
  readonly id: string;
  readonly name: string;
  readonly tone: MarkToneId;
  readonly role: "owner" | "delegate";
  /** Owner: the job title; delegate: the `YYYY-MM` they were assigned. */
  readonly note: string;
  readonly isViewer: boolean;
}

export interface BillingInvoiceSummaryDto {
  readonly id: string;
  readonly number: string;
  readonly issuedAt: string;
  readonly dueAt: string | null;
  readonly status: BillingInvoiceStatus;
  readonly kind: BillingInvoiceKind;
  readonly quantity: number;
  readonly from: string;
  readonly to: string;
  readonly days: number;
}

export interface BillingSplitDto {
  readonly id: string;
  readonly name: string;
  readonly count: number;
}

export interface BillingOverviewDto {
  readonly serverTime: string;
  /** When these numbers were read (the "Cập nhật" time); `asOf` is the usage data's own time. */
  readonly refreshedAt: string;
  readonly asOf: string;
  readonly viewer: { readonly canManage: boolean };
  readonly account: {
    readonly name: string;
    readonly workspaces: readonly { id: string; name: string }[];
  };
  readonly plan: {
    readonly tier: BillingPlanTier;
    readonly status: "active" | "past_due";
    readonly cadence: "yearly";
    readonly periodStart: string;
    readonly periodEnd: string;
    readonly autoRenewAt: string;
    readonly unitPrice: number;
    readonly vatPercent: number;
    readonly pendingDowngrade: { to: BillingPlanTier; at: string } | null;
  };
  readonly usage: {
    readonly seats: {
      used: number;
      total: number;
      perWorkspace: readonly BillingSplitDto[];
    };
    readonly storage: { usedGb: number; totalGb: number };
    readonly runs: {
      used: number;
      total: number;
      month: string;
      perWorkspace: readonly BillingSplitDto[];
    };
    readonly guests: { used: number; total: number; inWorkspace: number };
    readonly integrations: { inWorkspace: number; limit: number | null };
    readonly workspace: {
      id: string;
      name: string;
      members: number;
      runs: number;
    };
  };
  readonly features: {
    readonly included: readonly BillingFeatureKey[];
    readonly upgrade: readonly BillingFeatureKey[];
  };
  readonly payment: {
    readonly transfer: boolean;
    readonly card: {
      brand: string;
      last4: string;
      expires: string;
      status: "ok" | "declined";
      declinedAt: string | null;
    };
  } | null;
  readonly invoiceProfile: BillingInvoiceProfileDto | null;
  readonly recentInvoices: readonly BillingInvoiceSummaryDto[] | null;
  readonly managers: readonly BillingManagerDto[];
  readonly pastDue: {
    readonly invoiceId: string;
    readonly number: string;
    readonly issuedAt: string;
    readonly dueAt: string;
    readonly quantity: number;
    readonly cardLast4: string;
    readonly graceUntil: string;
    readonly restrictedFrom: string;
  } | null;
  readonly pendingPurchase: BillingPurchaseDto | null;
}

export type BillingFeatureKey =
  | "advancedReports"
  | "webhooks"
  | "audit1y"
  | "sso"
  | "unlimitedIntegrations"
  | "powerBi"
  | "scim"
  | "audit7y";

export interface BillingInvoiceProfileDto {
  readonly company: string;
  readonly taxId: string;
  readonly address: string;
  readonly email: string;
}

export interface BillingPurchaseDto {
  readonly id: string;
  readonly quantity: number;
  readonly status?: "pending" | "succeeded";
  readonly submittedAt: string;
  readonly lastCheckedAt: string;
}

export interface BillingSeatQuoteDto {
  readonly quantity: number;
  readonly unitPrice: number;
  readonly from: string;
  readonly to: string;
  readonly days: number;
  readonly yearDays: number;
  readonly amount: number;
  readonly vat: number;
  readonly vatPercent: number;
  readonly total: number;
  readonly seatsAfter: number;
  readonly seatsUsed: number;
  readonly card: { brand: string; last4: string; expires: string };
  readonly email: string;
}

export interface BillingPlanRowDto {
  readonly tier: BillingPlanTier;
  readonly monthlyPrice: number | null;
  readonly people:
    { kind: "max"; value: number } | { kind: "seats" } | { kind: "contract" };
  readonly storageGb: number | null;
  readonly runs: number | null;
  readonly advancedReports: boolean;
  readonly webhooks: boolean;
  readonly auditDays: number | null;
  readonly sso: "none" | "sso" | "sso-scim";
  readonly powerBi: boolean;
}

export interface BillingPlansDto {
  readonly current: BillingPlanTier;
  readonly seatsOwned: number;
  readonly seatsUsed: number;
  readonly autoRenewAt: string;
  readonly periodEnd: string;
  readonly vatPercent: number;
  readonly workspaceCount: number;
  readonly pendingDowngrade: BillingPlanTier | null;
  readonly plans: readonly BillingPlanRowDto[];
}

/**
 * An invoice as the producer serves it. Moments are ISO, amounts are in `currency` units. `status` is `Paid` only once the
 * payment provider reported the settlement; while an attempt has no known result `paymentPending` is true.
 */
export interface BillingInvoiceRowDto {
  readonly id: string;
  readonly number: string;
  readonly status: string;
  readonly overdue: boolean;
  readonly issuedAt: string;
  readonly dueAt: string | null;
  readonly paidAt: string | null;
  readonly lastPaymentFailedAt: string | null;
  readonly paymentPending: boolean;
  readonly canPay: boolean;
  readonly total: number;
  readonly currency: string;
  /** Of the first line, as the provider worded it. */
  readonly description: string | null;
  readonly periodStart: string | null;
  readonly periodEnd: string | null;
  readonly lineCount: number;
}

export interface BillingInvoicesDto {
  readonly invoices: readonly BillingInvoiceRowDto[];
  readonly hasMore: boolean;
}

export interface BillingInvoiceLineDto {
  readonly description: string;
  readonly quantity: number | null;
  readonly unitAmount: number | null;
  /** Negative for a credit. */
  readonly amount: number;
  readonly periodStart: string | null;
  readonly periodEnd: string | null;
}

/** `tax` and `discount` are what the provider reports; `null` when it reports none. Nothing is computed here. */
export interface BillingInvoiceDetailDto {
  readonly id: string;
  readonly number: string;
  readonly status: string;
  readonly overdue: boolean;
  readonly issuedAt: string;
  readonly dueAt: string | null;
  readonly paidAt: string | null;
  readonly lastPaymentFailedAt: string | null;
  readonly paymentPending: boolean;
  readonly canPay: boolean;
  readonly currency: string;
  readonly total: number;
  /** What a payment charges: the total after the balance the provider holds for the account. */
  readonly amountDue: number;
  readonly subtotal: number | null;
  readonly discount: number | null;
  readonly tax: number | null;
  readonly buyerName: string | null;
  readonly buyerTaxId: string | null;
  readonly lines: readonly BillingInvoiceLineDto[];
  readonly linesTruncated: boolean;
}

/**
 * Where a payment attempt stands for the person who clicked. The attempt being taken is not the invoice being paid: `sent`
 * lasts until the provider reports the result, and `action` means the bank wants the person on the provider's page.
 */
export type BillingPaymentUi =
  | "idle"
  | "sending"
  | "sent"
  | "action"
  | "declined"
  | "unknown"
  | "notPayable"
  | "failed";

export interface BillingDowngradeDto {
  readonly from: BillingPlanTier;
  readonly to: BillingPlanTier;
  readonly effectiveAt: string;
  readonly periodEnd: string;
  readonly newUnitPrice: number;
  readonly asOf: string;
  readonly workspaces: readonly string[];
  readonly pending: boolean;
  readonly runs: { from: number; to: number; used: number };
  readonly reports: { names: readonly string[] };
  readonly webhooks: { names: readonly string[] };
  readonly storage: {
    fromGb: number;
    toGb: number;
    usedGb: number;
    overGb: number;
  };
  readonly kept: { seatsOwned: number };
}

export interface BillingSeatSummaryDto {
  readonly used: number;
  readonly total: number;
  readonly sharedWith: readonly string[];
  readonly canBuy: boolean;
}

/** Where the Billing pages live; every href is real and every `onNavigate` is the in-app move. */
export interface BillingLink {
  readonly href: string;
  readonly onNavigate: () => void;
}
export interface BillingLinks {
  readonly overview: BillingLink;
  readonly compare: BillingLink;
  readonly invoices: BillingLink;
  readonly invoice: (invoiceId: string) => BillingLink;
  readonly downgrade: BillingLink;
  /** The overview with the buy-seats dialog open on `quantity` seats. */
  readonly buy: (quantity: number) => BillingLink;
  /** Integrations has no page yet: `null` draws the link inert. */
  readonly integrations: BillingLink | null;
}

export type BillingFormatters = ReportFormatters;
export const BILLING_TIME_ZONE = "Asia/Ho_Chi_Minh";

/** "05/09/2026" of a `YYYY-MM-DD` day. */
export const fullDay = (day: string): string =>
  `${day.slice(8, 10)}/${day.slice(5, 7)}/${day.slice(0, 4)}`;

/** "05/09" of a `YYYY-MM-DD` day. */
export const shortDay = (f: BillingFormatters, day: string): string =>
  dayLabel(f, day);

/** "10:38" of a moment, in Hanoi time. */
export const clockTime = (f: BillingFormatters, moment: string): string =>
  timeLabel(f, moment, BILLING_TIME_ZONE);

/** "08/2028" of a `YYYY-MM` month. */
export const monthYear = (month: string): string =>
  `${month.slice(5, 7)}/${month.slice(0, 4)}`;

/** "10" of a `YYYY-MM` month (the calendar month number). */
export const monthNumber = (month: string): string =>
  String(Number(month.slice(5, 7)));

/** A `YYYY-MM-DD` day of a moment the provider reported, in UTC like the subscription's period. */
export const utcDay = (moment: string): string =>
  new Date(moment).toISOString().slice(0, 10);

/** An amount in its own currency: the locale's dong template for VND, the currency's own form otherwise. */
export function currencyLabel(
  f: BillingFormatters,
  template: string,
  amount: number,
  currency: string,
): string {
  return currency === "VND"
    ? moneyLabel(f, template, amount)
    : f.number(amount, { style: "currency", currency });
}

/** Fills the locale's money template with a grouped amount. */
export function moneyLabel(
  f: BillingFormatters,
  template: string,
  amount: number,
): string {
  return template.replace("{{amount}}", f.number(amount));
}

/** A size in GB as "312 GB", or "1 TB" from 1000 GB up. */
export function sizeLabel(f: BillingFormatters, gb: number): string {
  return gb >= 1000 && gb % 1000 === 0
    ? `${f.number(gb / 1000)} TB`
    : `${f.number(gb)} GB`;
}
