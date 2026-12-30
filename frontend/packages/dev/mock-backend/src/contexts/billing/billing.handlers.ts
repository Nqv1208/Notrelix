/**
 * Billing — the Plans and billing pages of the 2026-10 Billing mockup (gap
 * `CTR-GAP-BILLING`, see docs/superpowers/be-blockers-2026-10.md, "BE
 * requirement from FE: Billing"):
 *
 *   billing.overview          — GET    /workspaces/:workspaceId/billing
 *   billing.plans             — GET    /workspaces/:workspaceId/billing/plans
 *   billing.downgradePreview  — GET    /workspaces/:workspaceId/billing/downgrade-preview
 *   billing.downgradeConfirm  — POST   /workspaces/:workspaceId/billing/downgrade
 *   billing.downgradeCancel   — DELETE /workspaces/:workspaceId/billing/downgrade
 *   billing.seatQuote         — GET    /workspaces/:workspaceId/billing/seat-quote
 *   billing.seatPurchase      — POST   /workspaces/:workspaceId/billing/seat-purchases
 *   billing.seatPurchaseCheck — POST   /workspaces/:workspaceId/billing/seat-purchases/:purchaseId/check
 *   billing.seatSummary       — GET    /workspaces/:workspaceId/seat-summary
 *
 * and what the producer serves (real contracts, not gaps):
 *
 *   Billing.Capabilities.List — GET    /workspaces/:workspaceId/billing/capabilities
 *   Billing.Managers.List     — GET    /workspaces/:workspaceId/billing/managers
 *   Billing.Subscription.Get  — GET    /workspaces/:workspaceId/billing/subscription
 *   Billing.Subscription.PreviewEnd — GET /workspaces/:workspaceId/billing/subscription/end-preview
 *   Billing.Subscription.Cancel — POST /workspaces/:workspaceId/billing/subscription/cancel
 *   Billing.Subscription.Resume — POST /workspaces/:workspaceId/billing/subscription/resume
 *   Billing.Trial.Start       — POST   /workspaces/:workspaceId/billing/trial
 *   Billing.Plan.Get          — GET    /workspaces/:workspaceId/billing/plan
 *   Billing.ContactSales.Request — POST /workspaces/:workspaceId/billing/contact-sales
 *   Billing.PaymentMethods.List — GET /workspaces/:workspaceId/billing/payment-methods
 *   Billing.PaymentMethods.StartSetup — POST .../billing/payment-methods/setups
 *   Billing.PaymentMethods.ConfirmSetup — POST .../billing/payment-methods/setups/confirm
 *   Billing.PaymentMethods.SetDefault — PUT .../billing/payment-methods/:methodId/default
 *   Billing.PaymentMethods.Remove — DELETE .../billing/payment-methods/:methodId
 *   Billing.Checkout.Start    — POST   /workspaces/:workspaceId/billing/checkout
 *   Billing.Portal.Open       — POST   /workspaces/:workspaceId/billing/portal
 *   Billing.Operation.Get     — GET    /workspaces/:workspaceId/billing/operations/:operationId
 *   Billing.Invoice.List      — GET    /workspaces/:workspaceId/billing/invoices
 *   Billing.Invoice.Get       — GET    /workspaces/:workspaceId/billing/invoices/:invoiceId
 *   Billing.Invoice.Pay       — POST   /workspaces/:workspaceId/billing/invoices/:invoiceId/payments
 *   Billing.Invoice.RequestDocument — POST /workspaces/:workspaceId/billing/invoices/:invoiceId/document
 */
import { defineMockOperation } from "../../operations/types";
import {
  created,
  forbidden,
  noContent,
  notFound,
  ok,
  validationError,
} from "../../transport/create-response";
import {
  BILLING_MANAGER_IDS,
  BILLING_PLAN_CATALOG,
  type BillingPlanCode,
  BILLING_PERIOD_END,
  BILLING_PERIOD_START,
  BILLING_UNIT_PRICE,
  BILLING_VAT_PERCENT,
  type StoredBillingOperation,
  type StoredInvoice,
  type StoredPaymentMethod,
} from "../../state/mock-billing";
import { mockIds } from "../../state/mock-ids";
import { personOf } from "../../state/mock-reports";
import type { MockStore } from "../../state/mock-store";

/**
 * What a succeeded operation links to. A payment, a cancellation and a resume link to nothing: the provider took them. The document is a data URL, so the
 * mock hands out a file without the network.
 */
function hostedUrlOf(
  operation: StoredBillingOperation,
  store: MockStore,
): string | null {
  switch (operation.kind) {
    case "Checkout":
      return "https://checkout.stripe.com/c/pay/cs_test_mock";
    case "Portal":
      return "https://billing.stripe.com/p/session/test_mock";
    case "InvoicePayment":
    case "SubscriptionCancel":
    case "SubscriptionResume":
      return null;
    case "InvoiceDocument": {
      const invoice = store.billing
        .invoiceList(store)
        .find((entry) => entry.id === operation.invoiceId);
      return invoice
        ? `data:application/pdf;charset=utf-8,${encodeURIComponent(pdfOf(invoice))}`
        : null;
    }
  }
}

/** The operation as the API shows it: pending until it is read once more, then succeeded with what it links to. */
function operationOf(
  operation: StoredBillingOperation,
  store: MockStore,
  settled: boolean,
) {
  return {
    id: operation.id,
    kind: operation.kind,
    status: settled ? "Succeeded" : "Pending",
    url: settled ? hostedUrlOf(operation, store) : null,
    expiresAt: settled ? store.getClock().offsetDays(1) : null,
    errorCode: null,
  };
}

const gap = { kind: "gap", gapId: "CTR-GAP-BILLING" } as const;

const ACCOUNT_NAME = "Tập đoàn Minh An";
const WORKSPACES = [
  {
    id: mockIds.workspaces.primary,
    name: "Minh An Group",
    seats: 86,
    runs: 3880,
  },
  {
    id: mockIds.workspaces.secondary,
    name: "Minh An Đà Nẵng",
    seats: 18,
    runs: 330,
  },
] as const;
const GUESTS = { used: 2, total: 50, inWorkspace: 2 } as const;
const STORAGE = { usedGb: 312, totalGb: 1000 } as const;
const RUNS_TOTAL = 25_000;
const INTEGRATIONS_IN_WORKSPACE = 4;
const PROFILE = {
  company: "Công ty CP Tập đoàn Minh An",
  taxId: "0101234567",
  address: "12 Láng Hạ, Ba Đình, Hà Nội",
  email: "ketoan@minhan.vn",
} as const;
const CARD = { brand: "Visa", last4: "4821", expires: "2028-08" } as const;
const QTY_MAX = 500;

const PLAN_ROWS = [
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
    monthlyPrice: BILLING_UNIT_PRICE,
    people: { kind: "seats" },
    storageGb: 1000,
    runs: RUNS_TOTAL,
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
] as const;

const isManager = (store: MockStore): boolean => {
  const id = store.getCurrentUser().id;
  return id === mockIds.users.owner || id === BILLING_MANAGER_IDS.executive;
};

function seatsUsed(): number {
  return WORKSPACES.reduce((sum, workspace) => sum + workspace.seats, 0);
}

function invoiceSummary(invoice: StoredInvoice) {
  return {
    id: invoice.id,
    number: invoice.number,
    issuedAt: invoice.issuedAt,
    dueAt: invoice.dueAt,
    status: invoice.status,
    kind: invoice.line.kind,
    quantity: invoice.line.quantity,
    from: invoice.line.from,
    to: invoice.line.to,
    days: invoice.line.days,
  };
}

function managersOf(store: MockStore) {
  const viewerId = store.getCurrentUser().id;
  const notes: Record<string, { role: string; note: string }> = {
    [BILLING_MANAGER_IDS.executive]: {
      role: "owner",
      note: "Tổng giám đốc",
    },
    [mockIds.users.owner]: { role: "delegate", note: "2026-03" },
  };
  return [BILLING_MANAGER_IDS.executive, mockIds.users.owner].flatMap((id) => {
    const person = personOf(store, id);
    return person
      ? [{ ...person, ...notes[id]!, isViewer: id === viewerId }]
      : [];
  });
}

function overviewOf(store: MockStore) {
  const billing = store.billing;
  const manage = isManager(store);
  const pastDue = billing.pastDueInvoice(store);
  const pending = billing.pending();
  const total = billing.seatsTotal();
  const invoices = billing.invoiceList(store);
  const pendingDowngrade = billing.pendingDowngrade();
  const card = pastDue
    ? { ...CARD, status: "declined", declinedAt: pastDue.issuedAt }
    : { ...CARD, status: "ok", declinedAt: null };
  return {
    serverTime: store.getClock().isoNow(),
    refreshedAt: store.getClock().offsetMinutes(-2),
    asOf: store.getClock().offsetMinutes(-3),
    viewer: { canManage: manage },
    account: {
      name: ACCOUNT_NAME,
      workspaces: WORKSPACES.map(({ id, name }) => ({ id, name })),
    },
    plan: {
      tier: "business",
      status: pastDue ? "past_due" : "active",
      cadence: "yearly",
      periodStart: BILLING_PERIOD_START,
      periodEnd: BILLING_PERIOD_END,
      autoRenewAt: "2027-01-01",
      unitPrice: BILLING_UNIT_PRICE,
      vatPercent: BILLING_VAT_PERCENT,
      pendingDowngrade: pendingDowngrade
        ? { to: pendingDowngrade, at: "2027-01-01" }
        : null,
    },
    usage: {
      seats: {
        used: seatsUsed(),
        total,
        perWorkspace: WORKSPACES.map(({ id, name, seats }) => ({
          id,
          name,
          count: seats,
        })),
      },
      storage: STORAGE,
      runs: {
        used: WORKSPACES.reduce((sum, workspace) => sum + workspace.runs, 0),
        total: RUNS_TOTAL,
        month: "2026-10",
        perWorkspace: WORKSPACES.map(({ id, name, runs }) => ({
          id,
          name,
          count: runs,
        })),
      },
      guests: GUESTS,
      integrations: { inWorkspace: INTEGRATIONS_IN_WORKSPACE, limit: null },
      workspace: {
        id: mockIds.workspaces.primary,
        name: WORKSPACES[0].name,
        members: WORKSPACES[0].seats,
        runs: WORKSPACES[0].runs,
      },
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
    payment: manage ? { transfer: true, card } : null,
    invoiceProfile: manage ? PROFILE : null,
    recentInvoices: manage ? invoices.slice(0, 4).map(invoiceSummary) : null,
    managers: managersOf(store),
    pastDue:
      manage && pastDue
        ? {
            invoiceId: pastDue.id,
            number: pastDue.number,
            issuedAt: pastDue.issuedAt,
            dueAt: pastDue.dueAt,
            quantity: pastDue.line.quantity,
            cardLast4: CARD.last4,
            graceUntil: "2026-10-19",
            restrictedFrom: "2026-10-20",
          }
        : null,
    pendingPurchase:
      manage && pending
        ? {
            id: pending.id,
            quantity: pending.quantity,
            submittedAt: pending.submittedAt,
            lastCheckedAt: pending.submittedAt,
          }
        : null,
  };
}

const moment = (day: string | null) => (day ? `${day}T02:00:00Z` : null);
const lineText = (line: StoredInvoice["line"]) =>
  line.kind === "plan-year"
    ? `Gói Business ${line.quantity} chỗ × 12 tháng`
    : `Thêm ${line.quantity} chỗ gói Business`;

/** The facts the list row and the detail of an invoice share, in the producer's shape. */
function invoiceFacts(store: MockStore, invoice: StoredInvoice) {
  const pending = store.billing.pendingPayment(invoice.id) !== undefined;
  const paid = invoice.status === "paid";
  return {
    id: invoice.id,
    number: invoice.number,
    status: paid ? "Paid" : "Open",
    overdue: !paid,
    issuedAt: moment(invoice.issuedAt),
    dueAt: moment(invoice.dueAt),
    paidAt: moment(invoice.paidAt),
    lastPaymentFailedAt: null,
    paymentPending: pending,
    canPay: !paid && !pending,
    total: invoice.total,
    currency: "VND",
  };
}

function invoiceRow(store: MockStore, invoice: StoredInvoice) {
  return {
    ...invoiceFacts(store, invoice),
    description: lineText(invoice.line),
    quantity: invoice.line.quantity,
    periodStart: moment(invoice.line.from),
    periodEnd: moment(invoice.line.to),
    lineCount: 1,
  };
}

function detailOf(store: MockStore, invoice: StoredInvoice) {
  return {
    ...invoiceFacts(store, invoice),
    amountDue: invoice.total,
    subtotal: invoice.subtotal,
    discount: null,
    tax: invoice.vat,
    buyerName: PROFILE.company,
    buyerTaxId: PROFILE.taxId,
    lines: [
      {
        description: lineText(invoice.line),
        quantity: invoice.line.quantity,
        unitAmount: Math.round(invoice.line.amount / invoice.line.quantity),
        amount: invoice.line.amount,
        periodStart: moment(invoice.line.from),
        periodEnd: moment(invoice.line.to),
      },
    ],
    linesTruncated: false,
  };
}

const pdfOf = (invoice: StoredInvoice): string =>
  `%PDF-1.1\n% ${invoice.number} ${invoice.total}\n`;

type Ws = { workspaceId: string };
type WithMethod = { workspaceId: string; methodId: string };
type WithInvoice = { workspaceId: string; invoiceId: string };
const INVOICE_PAGE = 50;

/** Stores a payment or document operation of an invoice; one pending payment answers a second click. */
function startInvoiceOperation(
  store: MockStore,
  kind: "InvoicePayment" | "InvoiceDocument",
  invoiceId: string,
  id: string | undefined,
) {
  if (!id)
    return validationError({ operationId: ["An operation id is required."] });
  const known = store.billing.operations.get(id);
  if (known) return ok(operationOf(known, store, false));
  const invoice = store.billing
    .invoiceList(store)
    .find((entry) => entry.id === invoiceId);
  if (!invoice) return notFound("The invoice was not found.");
  if (kind === "InvoicePayment") {
    const pending = store.billing.pendingPayment(invoiceId);
    if (pending) return ok(operationOf(pending, store, false));
    if (invoice.status === "paid")
      return {
        status: 409,
        body: {
          message: "The invoice cannot be paid.",
          errorCode: "CONFLICT",
          ruleCode: "billing.invoice.not-payable",
        },
      };
  }
  const stored: StoredBillingOperation = {
    id,
    kind,
    planCode: null,
    invoiceId,
    reads: 0,
  };
  store.billing.operations.set(id, stored);
  return ok(operationOf(stored, store, false));
}

/** The warning rule of the producer: the month before the expiry month up to its end, expired after it, declined first. */
function paymentMethodWarning(
  method: StoredPaymentMethod,
  declined: boolean,
  nowMs: number,
): "None" | "ExpiringSoon" | "Expired" | "Declined" {
  if (declined) return "Declined";
  const monthAfter = Date.UTC(method.expiryYear, method.expiryMonth, 1);
  const monthBefore = Date.UTC(method.expiryYear, method.expiryMonth - 2, 1);
  if (nowMs >= monthAfter) return "Expired";
  return nowMs >= monthBefore ? "ExpiringSoon" : "None";
}

const paymentMethodList = (store: MockStore) => {
  const pastDue = store.getConfig().state === "billing-past-due";
  const nowMs = store.getClock().now().getTime();
  return {
    items: store.billing.paymentMethods
      .filter((m) => !m.removed)
      .sort((a, b) => Number(b.isDefault) - Number(a.isDefault))
      .map((m) => ({
        id: m.id,
        brand: m.brand,
        last4: m.last4,
        expiryMonth: m.expiryMonth,
        expiryYear: m.expiryYear,
        isDefault: m.isDefault,
        warning: paymentMethodWarning(
          m,
          m.declined || (pastDue && m.isDefault),
          nowMs,
        ),
        version: m.version,
      })),
    // Only the Owner reaches this list in the mock world, and the Owner may change the cards.
    canManage: true,
  };
};

/** A named refusal: the category in `errorCode` and the specific rule in `ruleCode`, as the producer's problem body carries them. */
const refusal = (status: number, ruleCode: string, message: string) => ({
  status,
  body: {
    message,
    errorCode: status === 409 ? "conflict" : "business_rule_violation",
    ruleCode,
  },
});

const planOf = (code: BillingPlanCode) =>
  BILLING_PLAN_CATALOG.find((p) => p.code === code) ?? BILLING_PLAN_CATALOG[0];

const planDto = (plan: (typeof BILLING_PLAN_CATALOG)[number]) => ({
  code: plan.code,
  name: plan.name,
  tier: plan.tier,
  revision: plan.revision,
  price: { amount: plan.priceAmount, currency: "VND", period: "Monthly" },
  contractPriced: plan.contractPriced,
  limits: Object.entries(plan.limits).map(([code, limit]) => ({
    code,
    isUnlimited: limit === null,
    limit,
  })),
});

/** Account-wide usage the capabilities report: distinct members and guests, rules in the workspace. */
function usageOf(store: MockStore, workspaceId: string) {
  const members = new Set<string>();
  const guests = new Set<string>();
  for (const workspace of store.getWorkspaces()) {
    for (const member of store.getWorkspaceMembers(workspace.id)) {
      if (store.isMembershipSuspended(member.id)) continue;
      (member.role === "guest" ? guests : members).add(member.userId);
    }
  }
  return {
    AUTOMATION_RULE: store.workspaceAutomations.list(workspaceId).length,
    MEMBER_SEAT: members.size,
    GUEST_SEAT: guests.size,
    STORAGE_GB: 0,
  } as Record<string, number>;
}

const planOverview = (store: MockStore) => ({
  currentPlan: planDto(planOf(store.billing.planCode)),
  availablePlans: BILLING_PLAN_CATALOG.map(planDto),
  salesRequest: store.billing.salesRequestedAt
    ? { requestedAt: store.billing.salesRequestedAt }
    : null,
});

const TRIAL_DAYS = 14;

/** The provider bills the plan: only then can the account end it or take that back. */
const providerBills = (store: MockStore) =>
  store.billing.planCode !== "free" && store.billing.trialEndsAt === null;

/** The overdue payment of the world `billing-past-due`: the oldest unpaid invoice, the card that was declined, and the grace. */
function subscriptionOverdue(store: MockStore) {
  const invoice = store.billing.pastDueInvoice(store);
  if (!invoice) return null;
  const facts = invoiceFacts(store, invoice);
  return {
    since: "2026-10-05T17:00:00Z",
    restrictedFrom: "2026-10-20T00:00:00Z",
    newMembersRefused: false,
    invoice: {
      id: facts.id,
      number: facts.number,
      issuedAt: facts.issuedAt,
      dueAt: facts.dueAt,
      lastPaymentFailedAt: facts.dueAt,
      total: facts.total,
      currency: facts.currency,
      paymentPending: facts.paymentPending,
      canPay: facts.canPay,
    },
    card: { brand: CARD.brand, last4: CARD.last4, declined: true },
  };
}

/** Stores a request to end the subscription with its period, or to keep it; the plan changes when the request settles. */
function startSubscriptionChange(
  store: MockStore,
  kind: "SubscriptionCancel" | "SubscriptionResume",
  body: { operationId?: string; expectedVersion?: number } | undefined,
) {
  const id = body?.operationId;
  if (!id)
    return validationError({ operationId: ["An operation id is required."] });
  const conflict = (ruleCode: string, message: string) => ({
    status: 409,
    body: { message, errorCode: "CONFLICT", ruleCode },
  });
  const accepted = (operation: StoredBillingOperation) =>
    ok({
      alreadyInPlace: false,
      operation: operationOf(operation, store, false),
    });
  const known = store.billing.operations.get(id);
  if (known) return accepted(known);
  if (!providerBills(store))
    return conflict(
      "billing.subscription.not-managed",
      "The payment provider does not bill this subscription.",
    );
  const pending = store.billing.pendingSubscriptionChange();
  if (pending)
    return pending.kind === kind
      ? accepted(pending)
      : conflict(
          "billing.subscription.change-pending",
          "Another change of this subscription is waiting for the payment provider.",
        );
  if (store.billing.cancelAtPeriodEnd === (kind === "SubscriptionCancel"))
    return ok({ alreadyInPlace: true, operation: null });
  if (body.expectedVersion !== store.billing.subscriptionVersion)
    return conflict(
      "billing.subscription.stale",
      "The subscription changed since it was read.",
    );
  const stored: StoredBillingOperation = {
    id,
    kind,
    planCode: null,
    reads: 0,
  };
  store.billing.operations.set(id, stored);
  return accepted(stored);
}

/** The subscription read: a Free account may try Pro once; a trial shows its end and the Free plan it returns to. */
function subscriptionOverview(store: MockStore) {
  const { cancelAtPeriodEnd } = store.billing;
  const pending = store.billing.pendingSubscriptionChange();
  const overdue = subscriptionOverdue(store);
  const billed = providerBills(store);
  const trialing = store.billing.trialEndsAt !== null;
  const plan = planOf(store.billing.planCode);
  const free = plan.code === "free";
  return {
    planCode: plan.code,
    planName: plan.name,
    tier: plan.name,
    status: (overdue ? "PastDue" : "Active") as string,
    periodStart: `${BILLING_PERIOD_START}T00:00:00.000Z`,
    periodEnd: `${BILLING_PERIOD_END}T00:00:00.000Z`,
    trialEndsAt: null as string | null,
    cancelAtPeriodEnd,
    paymentFailing: overdue !== null,
    version: store.billing.subscriptionVersion,
    cancellation: {
      canManage: true,
      canCancel: billed && !cancelAtPeriodEnd && !pending,
      canResume: billed && cancelAtPeriodEnd && !pending,
      scheduledAt: cancelAtPeriodEnd
        ? `${BILLING_PERIOD_END}T00:00:00.000Z`
        : null,
      pendingChange: !pending
        ? null
        : pending.kind === "SubscriptionCancel"
          ? "Cancel"
          : "Resume",
      pendingOperationId: pending?.id ?? null,
    },
    overdue,
    managers: [
      { userId: "usr_owner", name: "Lan Phạm", isOwner: true, since: null },
    ],
    nextChange: {
      kind: cancelAtPeriodEnd ? "Cancels" : "Renews",
      at: `${BILLING_PERIOD_END}T00:00:00.000Z`,
    } as { kind: string; at: string } | null,
    trialOffers:
      free && !store.billing.proTrialUsed
        ? [{ planCode: "pro", planName: "Pro", days: TRIAL_DAYS }]
        : [],
    ...(trialing
      ? {
          status: "Trialing",
          trialEndsAt: store.billing.trialEndsAt,
          periodStart: store.getClock().isoNow(),
          periodEnd: store.billing.trialEndsAt,
          nextChange: { kind: "TrialEnds", at: store.billing.trialEndsAt },
        }
      : {}),
  };
}

export const billingOperations = [
  defineMockOperation<Ws, never, unknown>({
    id: "billing.managers",
    contract: { kind: "openapi", operationId: "Billing.Managers.List" },
    method: "GET",
    route: "/workspaces/:workspaceId/billing/managers",
    async handle({ params, store }) {
      if (!store.getWorkspace(params.workspaceId))
        return notFound("Workspace not found");
      if (store.getCurrentMemberRole(params.workspaceId) === "guest")
        return forbidden();
      return ok(subscriptionOverview(store).managers);
    },
  }),

  defineMockOperation<Ws, never, unknown>({
    id: "billing.subscription",
    contract: { kind: "openapi", operationId: "Billing.Subscription.Get" },
    method: "GET",
    route: "/workspaces/:workspaceId/billing/subscription",
    async handle({ params, store }) {
      if (!store.getWorkspace(params.workspaceId))
        return notFound("Workspace not found");
      // The real producer reads the subscription for ViewBilling, which the mock gives its owner persona (the account owner).
      if (store.getCurrentMemberRole(params.workspaceId) !== "owner")
        return forbidden();
      return ok(subscriptionOverview(store));
    },
  }),

  defineMockOperation<Ws, never, unknown>({
    id: "billing.subscription.end-preview",
    contract: {
      kind: "openapi",
      operationId: "Billing.Subscription.PreviewEnd",
    },
    method: "GET",
    route: "/workspaces/:workspaceId/billing/subscription/end-preview",
    async handle({ params, store }) {
      if (!store.getWorkspace(params.workspaceId))
        return notFound("Workspace not found");
      if (store.getCurrentMemberRole(params.workspaceId) !== "owner")
        return forbidden();
      const free = planOf("free");
      const usage = usageOf(store, params.workspaceId);
      return ok({
        planCode: free.code,
        planName: free.name,
        endsAt:
          store.billing.planCode === "free"
            ? null
            : `${BILLING_PERIOD_END}T00:00:00.000Z`,
        effects: Object.entries(
          free.limits as Record<string, number | null>,
        ).flatMap(([code, limit]) => {
          const used = usage[code] ?? 0;
          return limit !== null && used > limit
            ? [{ code, isIncluded: true, limit, used, over: used - limit }]
            : [];
        }),
      });
    },
  }),

  ...(["cancel", "resume"] as const).map((change) =>
    defineMockOperation<
      Ws,
      { operationId?: string; expectedVersion?: number },
      unknown
    >({
      id: `billing.subscription.${change}`,
      contract: {
        kind: "openapi",
        operationId:
          change === "cancel"
            ? "Billing.Subscription.Cancel"
            : "Billing.Subscription.Resume",
      },
      method: "POST",
      route: `/workspaces/:workspaceId/billing/subscription/${change}`,
      async handle({ params, body, store }) {
        if (!store.getWorkspace(params.workspaceId))
          return notFound("Workspace not found");
        if (store.getCurrentMemberRole(params.workspaceId) !== "owner")
          return forbidden();
        return startSubscriptionChange(
          store,
          change === "cancel" ? "SubscriptionCancel" : "SubscriptionResume",
          body,
        );
      },
    }),
  ),

  defineMockOperation<Ws, { planCode?: string }, unknown>({
    id: "billing.trial.start",
    contract: { kind: "openapi", operationId: "Billing.Trial.Start" },
    method: "POST",
    route: "/workspaces/:workspaceId/billing/trial",
    async handle({ params, body, store }) {
      if (!store.getWorkspace(params.workspaceId))
        return notFound("Workspace not found");
      if (store.getCurrentMemberRole(params.workspaceId) !== "owner")
        return forbidden();
      if (body?.planCode !== "pro")
        return validationError({ planCode: ["This plan has no trial."] });
      if (store.billing.trialEndsAt !== null) {
        // The same request again returns the running trial.
        return ok({
          planCode: "pro",
          planName: "Pro",
          trialEndsAt: store.billing.trialEndsAt,
          alreadyStarted: true,
        });
      }
      if (store.billing.proTrialUsed)
        return {
          status: 409,
          body: {
            message: "This account has already had its trial of this plan.",
            code: "billing.trial.already-used",
          },
        };
      if (store.billing.planCode !== "free")
        return {
          status: 409,
          body: {
            message: "A trial can start only from the Free plan.",
            code: "billing.trial.not-eligible",
          },
        };
      store.billing.proTrialUsed = true;
      store.billing.planCode = "pro";
      store.billing.trialEndsAt = store.getClock().offsetDays(TRIAL_DAYS);
      return ok({
        planCode: "pro",
        planName: "Pro",
        trialEndsAt: store.billing.trialEndsAt,
        alreadyStarted: false,
      });
    },
  }),

  defineMockOperation<Ws, never, unknown>({
    id: "billing.capabilities",
    contract: { kind: "openapi", operationId: "Billing.Capabilities.List" },
    method: "GET",
    route: "/workspaces/:workspaceId/billing/capabilities",
    async handle({ params, store }) {
      if (!store.getWorkspace(params.workspaceId))
        return notFound("Workspace not found");
      if (store.getCurrentMemberRole(params.workspaceId) !== "owner")
        return forbidden();
      const usage = usageOf(store, params.workspaceId);
      const limits = planOf(store.billing.planCode).limits as Record<
        string,
        number | null
      >;
      return ok(
        ["AUTOMATION_RULE", "MEMBER_SEAT", "GUEST_SEAT", "STORAGE_GB"].map(
          (code) => {
            const limit = limits[code] ?? null;
            const used = usage[code] ?? 0;
            return {
              code,
              isGranted: true,
              isUnlimited: limit === null,
              limit,
              used,
              remaining: limit === null ? null : Math.max(0, limit - used),
            };
          },
        ),
      );
    },
  }),

  defineMockOperation<Ws, never, unknown>({
    id: "billing.plan",
    contract: { kind: "openapi", operationId: "Billing.Plan.Get" },
    method: "GET",
    route: "/workspaces/:workspaceId/billing/plan",
    async handle({ params, store }) {
      if (!store.getWorkspace(params.workspaceId))
        return notFound("Workspace not found");
      // The real producer reads the plan for ViewBilling, which the mock gives its owner persona (the account owner).
      if (store.getCurrentMemberRole(params.workspaceId) !== "owner")
        return forbidden();
      return ok(planOverview(store));
    },
  }),

  defineMockOperation<{ accountId: string }, never, unknown>({
    id: "billing.account-plan-label",
    contract: {
      kind: "openapi",
      operationId: "Billing.AccountPlanLabel.Get",
    },
    method: "GET",
    route: "/accounts/:accountId/billing/plan-label",
    async handle({ params, store }) {
      // Only the Owner or Admin of the person's own Account reads it; any other Account is refused alike.
      if (
        params.accountId !== `account-${store.getCurrentUser().id}` ||
        !store.auth.accountOwner
      )
        return forbidden();
      const { code, name, tier } = planDto(planOf(store.billing.planCode));
      return ok({ code, name, tier });
    },
  }),

  defineMockOperation<Ws, never, unknown>({
    id: "billing.overview",
    contract: gap,
    method: "GET",
    route: "/workspaces/:workspaceId/billing",
    async handle({ store }) {
      return ok(overviewOf(store));
    },
  }),

  defineMockOperation<Ws, never, unknown>({
    id: "billing.plans",
    contract: gap,
    method: "GET",
    route: "/workspaces/:workspaceId/billing/plans",
    async handle({ store }) {
      if (!isManager(store)) return forbidden();
      return ok({
        current: "business",
        seatsOwned: store.billing.seatsTotal(),
        seatsUsed: seatsUsed(),
        autoRenewAt: "2027-01-01",
        periodEnd: BILLING_PERIOD_END,
        vatPercent: BILLING_VAT_PERCENT,
        workspaceCount: WORKSPACES.length,
        pendingDowngrade: store.billing.pendingDowngrade(),
        plans: PLAN_ROWS,
      });
    },
  }),

  defineMockOperation<Ws, never, unknown>({
    id: "billing.invoiceList",
    contract: { kind: "openapi", operationId: "Billing.Invoice.List" },
    method: "GET",
    route: "/workspaces/:workspaceId/billing/invoices",
    async handle({ params, request, store }) {
      if (!store.getWorkspace(params.workspaceId))
        return notFound("Workspace not found");
      if (!isManager(store)) return forbidden();
      const invoices = store.billing.invoiceList(store);
      const start = Number(request.searchParams.get("cursor") ?? 0);
      if (!Number.isInteger(start) || start < 0)
        return validationError({ cursor: ["The cursor is not valid."] });
      const end = start + INVOICE_PAGE;
      return ok({
        items: invoices
          .slice(start, end)
          .map((invoice) => invoiceRow(store, invoice)),
        nextCursor: end < invoices.length ? String(end) : null,
      });
    },
  }),

  defineMockOperation<WithInvoice, never, unknown>({
    id: "billing.invoiceGet",
    contract: { kind: "openapi", operationId: "Billing.Invoice.Get" },
    method: "GET",
    route: "/workspaces/:workspaceId/billing/invoices/:invoiceId",
    async handle({ params, store }) {
      if (!isManager(store)) return forbidden();
      const invoice = store.billing
        .invoiceList(store)
        .find((entry) => entry.id === params.invoiceId);
      return invoice ? ok(detailOf(store, invoice)) : notFound();
    },
  }),

  defineMockOperation<WithInvoice, { operationId?: string }, unknown>({
    id: "billing.invoicePayStart",
    contract: { kind: "openapi", operationId: "Billing.Invoice.Pay" },
    method: "POST",
    route: "/workspaces/:workspaceId/billing/invoices/:invoiceId/payments",
    async handle({ params, body, store }) {
      if (!isManager(store)) return forbidden();
      return startInvoiceOperation(
        store,
        "InvoicePayment",
        params.invoiceId,
        body?.operationId,
      );
    },
  }),

  defineMockOperation<WithInvoice, { operationId?: string }, unknown>({
    id: "billing.invoiceDocumentRequest",
    contract: {
      kind: "openapi",
      operationId: "Billing.Invoice.RequestDocument",
    },
    method: "POST",
    route: "/workspaces/:workspaceId/billing/invoices/:invoiceId/document",
    async handle({ params, body, store }) {
      if (!isManager(store)) return forbidden();
      return startInvoiceOperation(
        store,
        "InvoiceDocument",
        params.invoiceId,
        body?.operationId,
      );
    },
  }),

  defineMockOperation<Ws, never, unknown>({
    id: "billing.downgradePreview",
    contract: gap,
    method: "GET",
    route: "/workspaces/:workspaceId/billing/downgrade-preview",
    async handle({ store }) {
      if (!isManager(store)) return forbidden();
      return ok({
        from: "business",
        to: "pro",
        effectiveAt: "2027-01-01",
        periodEnd: BILLING_PERIOD_END,
        newUnitPrice: 89_000,
        asOf: store.getClock().offsetMinutes(-3),
        workspaces: WORKSPACES.map(({ name }) => name),
        pending: store.billing.pendingDowngrade() === "pro",
        runs: { from: RUNS_TOTAL, to: 5000, used: 4210 },
        reports: {
          names: [
            "Tổng quan triển khai ERP Q4",
            "Đóng sổ tháng 10",
            "Báo cáo tuần Ban giám đốc",
          ],
        },
        webhooks: { names: ["Trạng thái việc sang ERP cũ"] },
        storage: { fromGb: 1000, toGb: 250, usedGb: 312, overGb: 62 },
        kept: { seatsOwned: store.billing.seatsTotal() },
      });
    },
  }),

  defineMockOperation<Ws, { to?: string }, unknown>({
    id: "billing.downgradeConfirm",
    contract: gap,
    method: "POST",
    route: "/workspaces/:workspaceId/billing/downgrade",
    async handle({ body, store }) {
      if (!isManager(store)) return forbidden();
      if (body?.to !== "pro") return validationError({ to: ["unsupported"] });
      store.billing.setDowngrade("pro");
      return ok(overviewOf(store));
    },
  }),

  defineMockOperation<Ws, never, unknown>({
    id: "billing.downgradeCancel",
    contract: gap,
    method: "DELETE",
    route: "/workspaces/:workspaceId/billing/downgrade",
    async handle({ store }) {
      if (!isManager(store)) return forbidden();
      store.billing.setDowngrade(null);
      return noContent();
    },
  }),

  defineMockOperation<Ws, never, unknown>({
    id: "billing.seatQuote",
    contract: gap,
    method: "GET",
    route: "/workspaces/:workspaceId/billing/seat-quote",
    async handle({ request, store }) {
      if (!isManager(store)) return forbidden();
      const quantity = Number(request.searchParams.get("quantity"));
      if (!Number.isInteger(quantity) || quantity < 1 || quantity > QTY_MAX) {
        return validationError({ quantity: ["out-of-range"] });
      }
      return ok({
        ...store.billing.quote(store, quantity),
        seatsAfter: store.billing.seatsTotal() + quantity,
        seatsUsed: seatsUsed(),
        vatPercent: BILLING_VAT_PERCENT,
        card: CARD,
        email: PROFILE.email,
      });
    },
  }),

  defineMockOperation<Ws, { quantity?: number }, unknown>({
    id: "billing.seatPurchase",
    contract: gap,
    method: "POST",
    route: "/workspaces/:workspaceId/billing/seat-purchases",
    async handle({ body, store }) {
      if (!isManager(store)) return forbidden();
      const quantity = Number(body?.quantity);
      if (!Number.isInteger(quantity) || quantity < 1 || quantity > QTY_MAX) {
        return validationError({ quantity: ["out-of-range"] });
      }
      const purchase = store.billing.startPurchase(store, quantity);
      return created({
        id: purchase.id,
        quantity: purchase.quantity,
        status: purchase.status,
        submittedAt: purchase.submittedAt,
        lastCheckedAt: purchase.submittedAt,
      });
    },
  }),

  defineMockOperation<
    { workspaceId: string; purchaseId: string },
    never,
    unknown
  >({
    id: "billing.seatPurchaseCheck",
    contract: gap,
    method: "POST",
    route: "/workspaces/:workspaceId/billing/seat-purchases/:purchaseId/check",
    async handle({ params, store }) {
      if (!isManager(store)) return forbidden();
      const purchase = store.billing.purchase(params.purchaseId);
      if (!purchase) return notFound();
      const next = store.billing.checkPurchase(store, purchase);
      return ok({
        id: next.id,
        quantity: next.quantity,
        status: next.status,
        submittedAt: next.submittedAt,
        lastCheckedAt: next.submittedAt,
      });
    },
  }),

  defineMockOperation<Ws, unknown, unknown>({
    id: "billing.contactSales",
    contract: { kind: "openapi", operationId: "Billing.ContactSales.Request" },
    method: "POST",
    route: "/workspaces/:workspaceId/billing/contact-sales",
    async handle({ params, store }) {
      if (!store.getWorkspace(params.workspaceId))
        return notFound("Workspace not found");
      if (store.getCurrentMemberRole(params.workspaceId) !== "owner")
        return forbidden();
      // An open request answers a repeat: the first time is stored, later calls return it.
      const alreadyRequested = store.billing.salesRequestedAt !== null;
      store.billing.salesRequestedAt ??= store.getClock().isoNow();
      return ok({
        requestedAt: store.billing.salesRequestedAt,
        alreadyRequested,
      });
    },
  }),

  defineMockOperation<Ws, { operationId?: string; planCode?: string }, unknown>(
    {
      id: "billing.checkoutStart",
      contract: { kind: "openapi", operationId: "Billing.Checkout.Start" },
      method: "POST",
      route: "/workspaces/:workspaceId/billing/checkout",
      async handle({ params, body, store }) {
        if (!store.getWorkspace(params.workspaceId))
          return notFound("Workspace not found");
        if (store.getCurrentMemberRole(params.workspaceId) !== "owner")
          return forbidden();
        const id = body?.operationId;
        if (!id || body?.planCode !== "pro")
          return validationError({
            planCode: ["This plan cannot be bought online."],
          });
        // The same operation id answers a repeat; one pending checkout answers a second click.
        const known = store.billing.operations.get(id);
        if (known) return ok(operationOf(known, store, false));
        if (store.billing.planCode !== "free")
          return {
            status: 409,
            body: {
              message: "The account already has a subscription.",
              errorCode: "CONFLICT",
              ruleCode: "billing.operation.already-subscribed",
            },
          };
        const pending = [...store.billing.operations.values()].find(
          (o) => o.kind === "Checkout" && o.reads === 0,
        );
        if (pending) return ok(operationOf(pending, store, false));
        const stored: StoredBillingOperation = {
          id,
          kind: "Checkout",
          planCode: "pro",
          reads: 0,
        };
        store.billing.operations.set(id, stored);
        return ok(operationOf(stored, store, false));
      },
    },
  ),

  defineMockOperation<Ws, { operationId?: string }, unknown>({
    id: "billing.portalOpen",
    contract: { kind: "openapi", operationId: "Billing.Portal.Open" },
    method: "POST",
    route: "/workspaces/:workspaceId/billing/portal",
    async handle({ params, body, store }) {
      if (!store.getWorkspace(params.workspaceId))
        return notFound("Workspace not found");
      if (store.getCurrentMemberRole(params.workspaceId) !== "owner")
        return forbidden();
      const id = body?.operationId;
      if (!id)
        return validationError({
          operationId: ["An operation id is required."],
        });
      const known = store.billing.operations.get(id);
      if (known) return ok(operationOf(known, store, false));
      // A free account has no provider customer, so there is no portal to open.
      if (store.billing.planCode === "free")
        return {
          status: 409,
          body: {
            message: "The account has no payment customer yet.",
            errorCode: "CONFLICT",
            ruleCode: "billing.operation.no-customer",
          },
        };
      const stored: StoredBillingOperation = {
        id,
        kind: "Portal",
        planCode: null,
        reads: 0,
      };
      store.billing.operations.set(id, stored);
      return ok(operationOf(stored, store, false));
    },
  }),

  defineMockOperation<Ws & { operationId: string }, never, unknown>({
    id: "billing.operationGet",
    contract: { kind: "openapi", operationId: "Billing.Operation.Get" },
    method: "GET",
    route: "/workspaces/:workspaceId/billing/operations/:operationId",
    async handle({ params, store }) {
      if (!store.getWorkspace(params.workspaceId))
        return notFound("Workspace not found");
      if (!isManager(store)) return forbidden();
      const known = store.billing.operations.get(params.operationId);
      if (!known) return notFound("The operation was not found.");
      known.reads += 1;
      if (
        known.kind === "InvoicePayment" &&
        known.reads === 2 &&
        known.invoiceId
      )
        store.billing.settleInvoice(store, known.invoiceId);
      if (
        known.reads === 2 &&
        (known.kind === "SubscriptionCancel" ||
          known.kind === "SubscriptionResume")
      )
        store.billing.settleSubscriptionChange(known.kind);
      return ok(operationOf(known, store, known.reads > 1));
    },
  }),

  defineMockOperation<Ws, unknown, unknown>({
    id: "billing.paymentMethods.list",
    contract: { kind: "openapi", operationId: "Billing.PaymentMethods.List" },
    method: "GET",
    route: "/workspaces/:workspaceId/billing/payment-methods",
    async handle({ params, store }) {
      if (!store.getWorkspace(params.workspaceId))
        return notFound("Workspace not found");
      if (store.getCurrentMemberRole(params.workspaceId) !== "owner")
        return forbidden();
      return ok(paymentMethodList(store));
    },
  }),

  defineMockOperation<Ws, unknown, unknown>({
    id: "billing.paymentMethods.startSetup",
    contract: {
      kind: "openapi",
      operationId: "Billing.PaymentMethods.StartSetup",
    },
    method: "POST",
    route: "/workspaces/:workspaceId/billing/payment-methods/setups",
    async handle({ params, store }) {
      if (!store.getWorkspace(params.workspaceId))
        return notFound("Workspace not found");
      if (store.getCurrentMemberRole(params.workspaceId) !== "owner")
        return forbidden();
      // The provider's hosted page is not in the mock world: the person returns to the billing page at once, as if the card was entered.
      const sequence = store.billing.paymentMethodSequence + 1;
      return ok({
        url: `/workspaces/${params.workspaceId}/billing?payment-method=success&setup=cs_test_mock${sequence}`,
      });
    },
  }),

  defineMockOperation<Ws, { setupId?: string }, unknown>({
    id: "billing.paymentMethods.confirmSetup",
    contract: {
      kind: "openapi",
      operationId: "Billing.PaymentMethods.ConfirmSetup",
    },
    method: "POST",
    route: "/workspaces/:workspaceId/billing/payment-methods/setups/confirm",
    async handle({ params, body, store }) {
      if (!store.getWorkspace(params.workspaceId))
        return notFound("Workspace not found");
      if (store.getCurrentMemberRole(params.workspaceId) !== "owner")
        return forbidden();
      const setupId = body?.setupId ?? "";
      if (!/^cs_(test|live)_[A-Za-z0-9]{1,200}$/.test(setupId))
        return validationError({ setupId: ["The setup id is not valid."] });
      const billing = store.billing;
      // Confirming the same setup again stores one card and answers with the same list.
      if (!billing.confirmedSetups.has(setupId)) {
        billing.confirmedSetups.add(setupId);
        billing.paymentMethodSequence += 1;
        const first = !billing.paymentMethods.some(
          (m) => !m.removed && m.isDefault,
        );
        billing.paymentMethods.push({
          id: `mock-payment-method-${billing.paymentMethodSequence}`,
          brand: "mastercard",
          last4: "4444",
          expiryMonth: 12,
          expiryYear: 2029,
          isDefault: first,
          declined: false,
          version: 1,
          removed: false,
        });
      }
      return ok(paymentMethodList(store));
    },
  }),

  defineMockOperation<WithMethod, { expectedVersion?: number }, unknown>({
    id: "billing.paymentMethods.setDefault",
    contract: {
      kind: "openapi",
      operationId: "Billing.PaymentMethods.SetDefault",
    },
    method: "PUT",
    route: "/workspaces/:workspaceId/billing/payment-methods/:methodId/default",
    async handle({ params, body, store }) {
      if (!store.getWorkspace(params.workspaceId))
        return notFound("Workspace not found");
      if (store.getCurrentMemberRole(params.workspaceId) !== "owner")
        return forbidden();
      const cards = store.billing.paymentMethods.filter((m) => !m.removed);
      const method = cards.find((m) => m.id === params.methodId);
      if (!method) return notFound("This payment method was not found.");
      // The same default again is a no-op; a stale version is a conflict.
      if (method.isDefault) return noContent();
      if (
        body?.expectedVersion != null &&
        body.expectedVersion !== method.version
      )
        return refusal(
          409,
          "billing.payment-methods.conflict",
          "The payment methods changed. Reload and try again.",
        );
      for (const card of cards) {
        if (card.isDefault) {
          card.isDefault = false;
          card.version += 1;
        }
      }
      method.isDefault = true;
      method.version += 1;
      return noContent();
    },
  }),

  defineMockOperation<WithMethod, never, unknown>({
    id: "billing.paymentMethods.remove",
    contract: {
      kind: "openapi",
      operationId: "Billing.PaymentMethods.Remove",
    },
    method: "DELETE",
    route: "/workspaces/:workspaceId/billing/payment-methods/:methodId",
    async handle({ params, store }) {
      if (!store.getWorkspace(params.workspaceId))
        return notFound("Workspace not found");
      if (store.getCurrentMemberRole(params.workspaceId) !== "owner")
        return forbidden();
      const cards = store.billing.paymentMethods.filter((m) => !m.removed);
      const method = cards.find((m) => m.id === params.methodId);
      if (!method) return notFound("This payment method was not found.");
      if (cards.length === 1 && store.billing.planCode !== "free")
        return refusal(
          400,
          "billing.payment-methods.last-paid",
          "The only payment method of a paid plan cannot be removed. Add another one first.",
        );
      method.removed = true;
      method.version += 1;
      if (method.isDefault) {
        method.isDefault = false;
        const next = [...cards].reverse().find((m) => m.id !== method.id);
        if (next) {
          next.isDefault = true;
          next.version += 1;
        }
      }
      return noContent();
    },
  }),

  defineMockOperation<Ws, never, unknown>({
    id: "billing.seatSummary",
    contract: gap,
    method: "GET",
    route: "/workspaces/:workspaceId/seat-summary",
    async handle({ store }) {
      return ok({
        used: seatsUsed(),
        total: store.billing.seatsTotal(),
        sharedWith: [WORKSPACES[1].name],
        canBuy: isManager(store),
      });
    },
  }),
];
