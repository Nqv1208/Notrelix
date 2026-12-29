import { createFormatters } from "@notrelix/i18n";
import type {
  BillingDowngradeDto,
  BillingInvoiceDetailDto,
  BillingInvoiceRowDto,
  BillingInvoiceSummaryDto,
  BillingInvoicesDto,
  BillingLinks,
  BillingOverviewDto,
  BillingPlansDto,
  BillingSeatQuoteDto,
  BillingSeatSummaryDto,
} from "../web/billing/billing-models";
import { billingCopy } from "../web/billing/billing.copy";
import type { BillingOverdueDto } from "../web/billing/billing-past-due-banner";
import type { BillingSubscriptionDto } from "../web/billing/billing-subscription-surface";

/**
 * Mockup world of the Plans and billing pages (Final-Billing), for stories
 * and tests only: the Tập đoàn Minh An account on Monday 12/10/2026 10:40
 * (GMT+7), 104 of 110 seats in use. Deterministic: no clock, no random.
 */
const noop = () => undefined;
export const BILLING_FIXTURE_COPY = billingCopy("vi");
export const BILLING_FIXTURE_FORMATTERS = createFormatters("vi");

const link = { href: "#", onNavigate: noop };
export const BILLING_FIXTURE_LINKS: BillingLinks = {
  overview: link,
  compare: link,
  invoices: link,
  invoice: () => link,
  downgrade: link,
  buy: () => link,
  integrations: null,
};

const invoice = (
  number: string,
  issuedAt: string,
  quantity: number,
  extra: Partial<BillingInvoiceSummaryDto> = {},
): BillingInvoiceSummaryDto => ({
  id: `inv-${number}`,
  number,
  issuedAt,
  dueAt: null,
  status: "paid",
  kind: "seats-added",
  quantity,
  from: issuedAt,
  to: "2026-12-31",
  days: 118,
  ...extra,
});

const PAID = [
  invoice("HĐ-2026-0112", "2026-09-05", 4),
  invoice("HĐ-2026-0047", "2026-06-05", 6, { days: 210 }),
  invoice("HĐ-2026-0001", "2026-01-01", 100, {
    kind: "plan-year",
    from: "2026-01-01",
    days: 365,
  }),
];
const OVERDUE = invoice("HĐ-2026-0131", "2026-09-28", 4, {
  dueAt: "2026-10-05",
  status: "overdue",
  days: 95,
});

export function overviewFixture(
  options: { pastDue?: boolean; viewer?: boolean; pending?: boolean } = {},
): BillingOverviewDto {
  const manage = !options.viewer;
  return {
    serverTime: "2026-10-12T03:40:00.000Z",
    refreshedAt: "2026-10-12T03:38:00.000Z",
    asOf: "2026-10-12T03:37:00.000Z",
    viewer: { canManage: manage },
    account: {
      name: "Tập đoàn Minh An",
      workspaces: [
        { id: "ws-1", name: "Minh An Group" },
        { id: "ws-2", name: "Minh An Đà Nẵng" },
      ],
    },
    plan: {
      tier: "business",
      status: options.pastDue ? "past_due" : "active",
      cadence: "yearly",
      periodStart: "2026-01-01",
      periodEnd: "2026-12-31",
      autoRenewAt: "2027-01-01",
      unitPrice: 159_000,
      vatPercent: 8,
      pendingDowngrade: null,
    },
    usage: {
      seats: {
        used: 104,
        total: 110,
        perWorkspace: [
          { id: "ws-1", name: "Minh An Group", count: 86 },
          { id: "ws-2", name: "Minh An Đà Nẵng", count: 18 },
        ],
      },
      storage: { usedGb: 312, totalGb: 1000 },
      runs: {
        used: 4210,
        total: 25_000,
        month: "2026-10",
        perWorkspace: [
          { id: "ws-1", name: "Minh An Group", count: 3880 },
          { id: "ws-2", name: "Minh An Đà Nẵng", count: 330 },
        ],
      },
      guests: { used: 2, total: 50, inWorkspace: 2 },
      integrations: { inWorkspace: 4, limit: null },
      workspace: { id: "ws-1", name: "Minh An Group", members: 86, runs: 3880 },
    },
    features: {
      included: [
        "advancedReports",
        "webhooks",
        "audit1y",
        "sso",
        "unlimitedIntegrations",
      ],
      upgrade: ["powerBi", "scim", "audit7y"],
    },
    payment: manage
      ? {
          transfer: true,
          card: {
            brand: "Visa",
            last4: "4821",
            expires: "2028-08",
            status: options.pastDue ? "declined" : "ok",
            declinedAt: options.pastDue ? "2026-09-28" : null,
          },
        }
      : null,
    invoiceProfile: manage
      ? {
          company: "Công ty CP Tập đoàn Minh An",
          taxId: "0101234567",
          address: "12 Láng Hạ, Ba Đình, Hà Nội",
          email: "ketoan@minhan.vn",
        }
      : null,
    recentInvoices: manage
      ? options.pastDue
        ? [OVERDUE, ...PAID]
        : PAID
      : null,
    managers: [
      {
        id: "p-hung",
        name: "Trịnh Quốc Hưng",
        tone: "crimson",
        role: "owner",
        note: "Tổng giám đốc",
        isViewer: false,
      },
      {
        id: "p-ha",
        name: "Nguyễn Thu Hà",
        tone: "sage",
        role: "delegate",
        note: "2026-03",
        isViewer: manage,
      },
    ],
    pastDue:
      manage && options.pastDue
        ? {
            invoiceId: OVERDUE.id,
            number: OVERDUE.number,
            issuedAt: OVERDUE.issuedAt,
            dueAt: "2026-10-05",
            quantity: 4,
            cardLast4: "4821",
            graceUntil: "2026-10-19",
            restrictedFrom: "2026-10-20",
          }
        : null,
    pendingPurchase: options.pending
      ? {
          id: "purchase-1",
          quantity: 10,
          submittedAt: "2026-10-12T03:41:00.000Z",
          lastCheckedAt: "2026-10-12T03:41:00.000Z",
        }
      : null,
  };
}

export const PLANS_FIXTURE: BillingPlansDto = {
  current: "business",
  seatsOwned: 110,
  seatsUsed: 104,
  autoRenewAt: "2027-01-01",
  periodEnd: "2026-12-31",
  vatPercent: 8,
  workspaceCount: 2,
  pendingDowngrade: null,
  plans: [
    {
      tier: "free",
      monthlyPrice: 0,
      people: { kind: "max", value: 10 },
      storageGb: 5,
      runs: 500,
      advancedReports: false,
      webhooks: false,
      auditDays: null,
      sso: "none",
      powerBi: false,
    },
    {
      tier: "pro",
      monthlyPrice: 89_000,
      people: { kind: "seats" },
      storageGb: 250,
      runs: 5000,
      advancedReports: false,
      webhooks: false,
      auditDays: 90,
      sso: "none",
      powerBi: false,
    },
    {
      tier: "business",
      monthlyPrice: 159_000,
      people: { kind: "seats" },
      storageGb: 1000,
      runs: 25_000,
      advancedReports: true,
      webhooks: true,
      auditDays: 365,
      sso: "sso",
      powerBi: false,
    },
    {
      tier: "enterprise",
      monthlyPrice: null,
      people: { kind: "contract" },
      storageGb: null,
      runs: null,
      advancedReports: true,
      webhooks: true,
      auditDays: 2555,
      sso: "sso-scim",
      powerBi: true,
    },
  ],
};

const PAID_INVOICE: BillingInvoiceRowDto = {
  id: "inv-2026-0112",
  number: "HĐ-2026-0112",
  status: "Paid",
  overdue: false,
  issuedAt: "2026-09-05T02:00:00Z",
  dueAt: null,
  paidAt: "2026-09-05T02:00:05Z",
  lastPaymentFailedAt: null,
  paymentPending: false,
  canPay: false,
  total: 2_664_719,
  currency: "VND",
  description: "Thêm 4 chỗ gói Business",
  periodStart: "2026-09-05T00:00:00Z",
  periodEnd: "2026-12-31T00:00:00Z",
  lineCount: 1,
};

/** An open invoice the reader may pay, before any attempt. */
export const OPEN_INVOICE_ROW_FIXTURE: BillingInvoiceRowDto = {
  ...PAID_INVOICE,
  id: "inv-2026-0131",
  number: "HĐ-2026-0131",
  status: "Open",
  issuedAt: "2026-09-28T02:00:00Z",
  dueAt: "2026-10-05T02:00:00Z",
  paidAt: null,
  canPay: true,
};

export const INVOICES_FIXTURE: BillingInvoicesDto = {
  invoices: [
    PAID_INVOICE,
    {
      ...PAID_INVOICE,
      id: "inv-2026-0001",
      number: "HĐ-2026-0001",
      issuedAt: "2026-01-01T02:00:00Z",
      paidAt: "2026-01-01T02:00:05Z",
      description: "Gói Business 100 chỗ × 12 tháng",
      periodStart: "2026-01-01T00:00:00Z",
      lineCount: 3,
    },
  ],
  hasMore: false,
};

export const INVOICE_DETAIL_FIXTURE: BillingInvoiceDetailDto = {
  id: PAID_INVOICE.id,
  number: PAID_INVOICE.number,
  status: "Paid",
  overdue: false,
  issuedAt: PAID_INVOICE.issuedAt,
  dueAt: null,
  paidAt: PAID_INVOICE.paidAt,
  lastPaymentFailedAt: null,
  paymentPending: false,
  canPay: false,
  currency: "VND",
  total: 2_664_719,
  amountDue: 2_664_719,
  subtotal: 2_467_332,
  discount: null,
  tax: 197_387,
  buyerName: "Công ty CP Tập đoàn Minh An",
  buyerTaxId: "0101234567",
  lines: [
    {
      description: "Thêm 4 chỗ gói Business",
      quantity: 4,
      unitAmount: 616_833,
      amount: 2_467_332,
      periodStart: "2026-09-05T00:00:00Z",
      periodEnd: "2026-12-31T00:00:00Z",
    },
  ],
  linesTruncated: false,
};

export const OPEN_INVOICE_DETAIL_FIXTURE: BillingInvoiceDetailDto = {
  ...INVOICE_DETAIL_FIXTURE,
  id: OPEN_INVOICE_ROW_FIXTURE.id,
  number: OPEN_INVOICE_ROW_FIXTURE.number,
  status: "Open",
  issuedAt: OPEN_INVOICE_ROW_FIXTURE.issuedAt,
  dueAt: OPEN_INVOICE_ROW_FIXTURE.dueAt,
  paidAt: null,
  canPay: true,
};

export const DOWNGRADE_FIXTURE: BillingDowngradeDto = {
  from: "business",
  to: "pro",
  effectiveAt: "2027-01-01",
  periodEnd: "2026-12-31",
  newUnitPrice: 89_000,
  asOf: "2026-10-12T03:37:00.000Z",
  workspaces: ["Minh An Group", "Minh An Đà Nẵng"],
  pending: false,
  runs: { from: 25_000, to: 5000, used: 4210 },
  reports: {
    names: [
      "Tổng quan triển khai ERP Q4",
      "Đóng sổ tháng 10",
      "Báo cáo tuần Ban giám đốc",
    ],
  },
  webhooks: { names: ["Trạng thái việc sang ERP cũ"] },
  storage: { fromGb: 1000, toGb: 250, usedGb: 312, overGb: 62 },
  kept: { seatsOwned: 110 },
};

export const QUOTE_FIXTURE: BillingSeatQuoteDto = {
  quantity: 10,
  unitPrice: 159_000,
  from: "2026-10-12",
  to: "2026-12-31",
  days: 81,
  yearDays: 365,
  amount: 4_234_192,
  vat: 338_735,
  vatPercent: 8,
  total: 4_572_927,
  seatsAfter: 120,
  seatsUsed: 104,
  card: { brand: "Visa", last4: "4821", expires: "2028-08" },
  email: "ketoan@minhan.vn",
};

export const SEATS_FIXTURE: BillingSeatSummaryDto = {
  used: 104,
  total: 110,
  sharedWith: ["Minh An Đà Nẵng"],
  canBuy: true,
};

export const INVITE_EMAILS = [
  "lan.do@minhan.vn",
  "son.pham@minhan.vn",
  "hieu.ngo@minhan.vn",
  "trang.le@minhan.vn",
  "duc.vo@minhan.vn",
  "mai.hoang@minhan.vn",
  "nam.dinh@minhan.vn",
] as const;

/** The overdue invoice of the board `qua-han`, as the producer reports it: due 05/10, grace through 19/10. */
export const BILLING_FIXTURE_OVERDUE: BillingOverdueDto = {
  restrictedFrom: "2026-10-20T00:00:00Z",
  newMembersRefused: false,
  invoice: {
    id: "inv-HĐ-2026-0131",
    number: "HĐ-2026-0131",
    issuedAt: "2026-09-28T02:00:00Z",
    dueAt: "2026-10-05T02:00:00Z",
    total: 1_938_541,
    currency: "VND",
    paymentPending: false,
    canPay: true,
  },
  card: { brand: "visa", last4: "4821", declined: true },
};

/** A paid plan the provider bills, as its Owner reads it. */
export const BILLING_FIXTURE_SUBSCRIPTION: BillingSubscriptionDto = {
  planCode: "pro",
  planName: "Pro",
  status: "Active",
  periodStart: "2026-10-01T00:00:00Z",
  periodEnd: "2026-11-01T00:00:00Z",
  trialEndsAt: null,
  cancelAtPeriodEnd: false,
  paymentFailing: false,
  nextChange: { kind: "Renews", at: "2026-11-01T00:00:00Z" },
  trialOffers: [],
  version: 4,
  cancellation: {
    canManage: true,
    canCancel: true,
    canResume: false,
    pendingChange: null,
  },
  overdue: null,
  managers: [],
};
