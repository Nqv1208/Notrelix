import type * as React from "react";
import { cn } from "@notrelix/ui-web";
import { formatCopy } from "../shell/shell-models";
import type { BillingCopy } from "./billing.copy";
import {
  BILLING_BTN,
  BILLING_BTN_PRIMARY,
  BillingGlyph,
  LNKB,
} from "./billing-parts";
import {
  currencyLabel,
  shortDay,
  utcDay,
  type BillingFormatters,
  type BillingPaymentUi,
} from "./billing-models";

/**
 * The past-due banner of the board `qua-han`: what is owed, what happens and when, that no data is touched, and what to do. The
 * words go beside the buttons when there is room and above them when there is not.
 */
export function PastDueBanner({
  titleId,
  title,
  reason,
  lines,
  safe,
  safeDetail,
  note,
  actions,
}: {
  titleId: string;
  title: string;
  reason?: React.ReactNode;
  lines: readonly { readonly lead: string; readonly rest: string }[];
  safe: string;
  safeDetail: string;
  note?: React.ReactNode;
  actions?: React.ReactNode;
}) {
  return (
    <div className="@container">
      <div
        role="status"
        aria-labelledby={titleId}
        data-f="banner"
        className="grid grid-cols-[18px_minmax(0,1fr)] items-start gap-x-3 gap-y-2.5 rounded-[12px] border border-warning-text/40 bg-warning-subtle px-4 py-3.5 @xl:grid-cols-[18px_minmax(0,1fr)_auto]"
      >
        <BillingGlyph
          name="warn"
          className="mt-px size-[18px] text-warning-text"
        />
        <div className="min-w-0">
          <b
            id={titleId}
            className="block text-body leading-[1.45] font-[650] text-foreground"
          >
            {title}
          </b>
          {reason ? (
            <p className="mt-1 mb-0 text-compact leading-[1.5] text-foreground">
              {reason}
            </p>
          ) : null}
          <ul className="mt-1.5 mb-0 list-disc pl-[18px] text-compact leading-[1.55] text-foreground">
            {lines.map((line) => (
              <li key={line.lead}>
                <b className="font-bold">{line.lead}</b>
                {line.rest}
              </li>
            ))}
          </ul>
          <p className="mt-1 mb-0 text-compact leading-[1.5] text-foreground">
            <b className="font-bold">{safe}</b> {safeDetail}
          </p>
          {note}
        </div>
        {actions ? (
          <div className="col-start-2 flex flex-row flex-wrap items-stretch gap-1.5 @xl:col-start-3 @xl:flex-col">
            {actions}
          </div>
        ) : null}
      </div>
    </div>
  );
}

/** The invoice an overdue account owes, as the backend reports it. */
export interface BillingOverdueInvoiceDto {
  readonly id: string;
  readonly number: string;
  readonly issuedAt: string;
  readonly dueAt: string | null;
  readonly total: number;
  readonly currency: string;
  /** A payment attempt waits for the bank. */
  readonly paymentPending: boolean;
  readonly canPay: boolean;
}

/** An account whose payment is overdue. `restrictedFrom` is the first moment new people are refused, or `null` with no known start. */
export interface BillingOverdueDto {
  readonly restrictedFrom: string | null;
  readonly newMembersRefused: boolean;
  readonly invoice: BillingOverdueInvoiceDto | null;
  readonly card: {
    readonly brand: string;
    readonly last4: string;
    readonly declined: boolean;
  } | null;
}

export interface BillingOverdueBannerProps {
  readonly copy: BillingCopy;
  readonly formatters: BillingFormatters;
  readonly overdue: BillingOverdueDto;
  /** Whether the reader may pay and change the card. */
  readonly canManage: boolean;
  readonly payment: {
    readonly state: BillingPaymentUi;
    /** The provider's page a bank sends the person to. */
    readonly actionUrl: string | null;
    readonly onPay: (invoiceId: string) => void;
  };
  readonly card: { readonly opening: boolean; readonly onChange: () => void };
}

/** The last whole day before the restriction starts. */
const dayBefore = (moment: string) =>
  utcDay(new Date(Date.parse(moment) - 1).toISOString());

/**
 * The past-due banner of an account on the real backend: the invoice and the card from the billing records, the grace as the
 * server applies it, and a payment that is only called paid once the provider reports it.
 */
export function BillingOverdueBanner({
  copy,
  formatters: f,
  overdue,
  canManage,
  payment,
  card,
}: BillingOverdueBannerProps) {
  const text = copy.overdue;
  const pay = copy.invoices.detail;
  const { invoice, restrictedFrom } = overdue;
  const day = (moment: string) => shortDay(f, utcDay(moment));

  let reason: string | null = null;
  if (invoice) {
    const values = {
      total: currencyLabel(f, copy.money, invoice.total, invoice.currency),
      dates: formatCopy(invoice.dueAt ? text.issuedDue : text.issued, {
        issued: day(invoice.issuedAt),
        due: invoice.dueAt ? day(invoice.dueAt) : "",
      }),
    };
    if (overdue.card?.declined) {
      const brands: Readonly<Record<string, string>> =
        copy.paymentMethods.brands;
      reason = formatCopy(text.declined, {
        ...values,
        card: formatCopy(copy.paymentMethods.card, {
          brand:
            brands[overdue.card.brand] ?? copy.paymentMethods.brands.unknown,
          last4: overdue.card.last4,
        }),
      });
    } else reason = formatCopy(text.unpaid, values);
  }

  const lines = overdue.newMembersRefused
    ? [
        {
          lead: restrictedFrom
            ? formatCopy(text.sinceLead, { day: day(restrictedFrom) })
            : text.nowLead,
          rest: text.restrictedRest,
        },
      ]
    : restrictedFrom
      ? [
          {
            lead: formatCopy(copy.banner.graceLead, {
              day: shortDay(f, dayBefore(restrictedFrom)),
            }),
            rest: text.graceRest,
          },
          {
            lead: formatCopy(copy.banner.restrictedLead, {
              day: day(restrictedFrom),
            }),
            rest: text.restrictedRest,
          },
        ]
      : [];

  const sending = payment.state === "sending";
  const waiting = invoice?.paymentPending === true;
  const outcome: Partial<Record<BillingPaymentUi, string>> = {
    action: pay.action,
    declined: pay.declined,
    failed: pay.payFailed,
    notPayable: pay.notPayable,
    unknown: pay.unknown,
  };
  const words = outcome[payment.state] ?? (waiting ? pay.sent : undefined);
  const noteClass =
    "mt-1.5 mb-0 text-compact leading-[1.5] font-semibold text-foreground";
  return (
    <PastDueBanner
      titleId="billing-overdue"
      title={
        invoice
          ? formatCopy(text.title, { number: invoice.number })
          : text.titleNoInvoice
      }
      reason={reason}
      lines={lines}
      safe={copy.banner.safe}
      safeDetail={copy.banner.safeDetail}
      note={
        <>
          {words ? <p className={noteClass}>{words}</p> : null}
          {payment.state === "action" && payment.actionUrl ? (
            <a
              href={payment.actionUrl}
              target="_blank"
              rel="noopener noreferrer"
              className={cn(LNKB, "mt-1")}
            >
              {pay.openAction}
            </a>
          ) : null}
          {canManage ? null : <p className={noteClass}>{text.askOwner}</p>}
        </>
      }
      actions={
        canManage ? (
          <>
            {invoice && (invoice.canPay || sending || waiting) ? (
              <button
                type="button"
                disabled={sending || waiting}
                onClick={() => payment.onPay(invoice.id)}
                className={BILLING_BTN_PRIMARY}
              >
                {sending
                  ? pay.paying
                  : waiting
                    ? pay.processing
                    : copy.banner.payNow}
              </button>
            ) : null}
            <button
              type="button"
              disabled={card.opening}
              onClick={card.onChange}
              className={BILLING_BTN}
            >
              {card.opening
                ? copy.paymentMethods.adding
                : copy.banner.changeCard}
            </button>
          </>
        ) : undefined
      }
    />
  );
}
