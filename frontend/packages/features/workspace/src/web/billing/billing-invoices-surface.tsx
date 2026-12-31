import * as React from "react";
import { cn } from "@notrelix/ui-web";
import { formatCopy } from "../shell/shell-models";
import type { SectionState } from "../home/home-models";
import {
  BILLING_BTN,
  BILLING_BTN_PRIMARY,
  BackLink,
  BillingGlyph,
  BOX,
  BOX_TEXT,
  BOX_TITLE,
  CARD,
  InfoNote,
  LNKB,
  MONO,
  NavAnchor,
  PageHead,
  Tag,
} from "./billing-parts";
import { CalcSub } from "./billing-dialogs";
import {
  currencyLabel,
  fullDay,
  shortDay,
  utcDay,
  type BillingFormatters,
  type BillingInvoiceDetailDto,
  type BillingInvoicesDto,
  type BillingLinks,
  type BillingPaymentUi,
} from "./billing-models";
import type { BillingCopy } from "./billing.copy";

export interface BillingInvoicesProps {
  readonly copy: BillingCopy;
  readonly formatters: BillingFormatters;
  readonly links: BillingLinks;
  /** The account's name when the page knows it. */
  readonly accountName?: string;
  readonly state: SectionState<BillingInvoicesDto> | { status: "forbidden" };
  readonly selectedId: string | null;
  readonly detail:
    SectionState<BillingInvoiceDetailDto> | { status: "missing" } | null;
  readonly more: "idle" | "loading" | "failed";
  readonly onMore: () => void;
  readonly payment: {
    readonly state: BillingPaymentUi;
    /** The provider's page for this payment, when the bank wants the person there. */
    readonly actionUrl: string | null;
    readonly onPay: (invoiceId: string) => void;
  };
  readonly document: {
    readonly state: "idle" | "preparing" | "failed";
    readonly onDownload: (invoiceId: string) => void;
  };
  readonly onRetry: () => void;
  readonly onRetryDetail: () => void;
}

const SMALL =
  "block text-caption tracking-normal leading-[1.45] text-meta-foreground";
const NOTE = "m-0 text-crumb leading-[1.5]";

type InvoiceFacts = Pick<
  BillingInvoiceDetailDto,
  "status" | "overdue" | "paymentPending" | "lastPaymentFailedAt"
>;

/** The one word an invoice is shown with; `Paid` is only ever what the provider reported. */
function tagOf(copy: BillingCopy, invoice: InvoiceFacts) {
  const s = copy.invoices.status;
  if (invoice.status === "Paid") return { tone: "ok", text: s.paid } as const;
  if (invoice.status === "Void")
    return { tone: "neutral", text: s.void } as const;
  if (invoice.paymentPending) return { tone: "acc", text: s.pending } as const;
  if (invoice.status === "Uncollectible")
    return { tone: "warn", text: s.uncollectible } as const;
  if (invoice.lastPaymentFailedAt)
    return { tone: "warn", text: s.failed } as const;
  if (invoice.overdue) return { tone: "warn", text: s.overdue } as const;
  return { tone: "neutral", text: s.open } as const;
}

function rangeOf(
  f: BillingFormatters,
  from: string | null,
  to: string | null,
): string | null {
  return from && to
    ? `${shortDay(f, utcDay(from))} – ${fullDay(utcDay(to))}`
    : null;
}

function PaymentPart({
  copy,
  detail,
  payment,
}: {
  copy: BillingCopy;
  detail: BillingInvoiceDetailDto;
  payment: BillingInvoicesProps["payment"];
}) {
  const d = copy.invoices.detail;
  const sending = payment.state === "sending";
  const waiting = detail.paymentPending;
  // The invoice itself settles the question: once it is paid no note of an earlier attempt is left.
  if (detail.status === "Paid" || detail.status === "Void") return null;
  const note =
    payment.state === "action" && payment.actionUrl ? (
      <p role="status" className={cn(NOTE, "text-muted-foreground")}>
        {d.action}{" "}
        <a
          href={payment.actionUrl}
          target="_blank"
          rel="noopener noreferrer"
          className={LNKB}
        >
          {d.openAction}
        </a>
      </p>
    ) : payment.state === "declined" ||
      payment.state === "failed" ||
      payment.state === "notPayable" ? (
      <p role="alert" className={cn(NOTE, "text-danger-text")}>
        {payment.state === "declined"
          ? d.declined
          : payment.state === "failed"
            ? d.payFailed
            : d.notPayable}
      </p>
    ) : payment.state === "unknown" ? (
      <p role="alert" className={cn(NOTE, "text-warning-text")}>
        {d.unknown}
      </p>
    ) : waiting || payment.state === "sent" ? (
      <p role="status" className={cn(NOTE, "text-muted-foreground")}>
        {d.sent}
      </p>
    ) : detail.lastPaymentFailedAt ? (
      <p className={cn(NOTE, "text-warning-text")}>
        {formatCopy(d.lastFailed, {
          day: fullDay(utcDay(detail.lastPaymentFailedAt)),
        })}
      </p>
    ) : null;
  return (
    <>
      {note}
      {detail.canPay || sending || waiting ? (
        <button
          type="button"
          disabled={sending || waiting || !detail.canPay}
          onClick={() => payment.onPay(detail.id)}
          className={cn(BILLING_BTN_PRIMARY, "self-start")}
        >
          {sending ? d.paying : waiting ? d.processing : d.pay}
        </button>
      ) : null}
    </>
  );
}

function InvoiceDetail({
  copy,
  formatters: f,
  detail,
  payment,
  document,
}: {
  copy: BillingCopy;
  formatters: BillingFormatters;
  detail: BillingInvoiceDetailDto;
  payment: BillingInvoicesProps["payment"];
  document: BillingInvoicesProps["document"];
}) {
  const d = copy.invoices.detail;
  const money = (amount: number) =>
    currencyLabel(f, copy.money, amount, detail.currency);
  const tag = tagOf(copy, detail);
  const issued = fullDay(utcDay(detail.issuedAt));
  const row = (
    key: string,
    label: React.ReactNode,
    value: string,
    total = false,
  ) => (
    <div
      key={key}
      role="row"
      className={cn(
        "flex items-baseline gap-3 border-t border-line px-3 py-[9px] text-compact leading-[1.45] first:border-t-0",
        total && "bg-background text-body leading-[1.45] font-[650]",
      )}
    >
      <span role="cell">{label}</span>
      <span
        role="cell"
        className="ml-auto whitespace-nowrap [font-variant-numeric:tabular-nums]"
      >
        {value}
      </span>
    </div>
  );
  const settled = detail.status === "Paid" || detail.status === "Void";
  const balance = detail.total - detail.amountDue;
  return (
    <section
      data-f="invd"
      aria-labelledby="invd-t"
      className={cn(CARD, "flex flex-col gap-3 p-4")}
    >
      <div className="flex items-center gap-2">
        <h3
          id="invd-t"
          className={cn(
            MONO,
            "m-0 text-prose leading-[1.45] font-[650] text-foreground",
          )}
        >
          {detail.number}
        </h3>
        <Tag tone={tag.tone}>{tag.text}</Tag>
      </div>
      <div className="text-crumb leading-[1.5] text-foreground">
        <span className="block text-caption tracking-normal leading-[1.5] text-meta-foreground">
          {detail.paidAt
            ? formatCopy(d.issuedPaid, {
                issued,
                paid: fullDay(utcDay(detail.paidAt)),
              })
            : detail.dueAt
              ? formatCopy(d.issuedDue, {
                  issued,
                  due: fullDay(utcDay(detail.dueAt)),
                })
              : formatCopy(d.issued, { issued })}
        </span>
      </div>
      {detail.buyerName || detail.buyerTaxId ? (
        <div className="text-crumb leading-[1.5] text-foreground">
          <span className="block text-caption tracking-normal leading-[1.5] text-meta-foreground">
            {d.buyer}
          </span>
          {[
            detail.buyerName,
            detail.buyerTaxId
              ? formatCopy(d.taxId, { taxId: detail.buyerTaxId })
              : null,
          ]
            .filter(Boolean)
            .join(" · ")}
        </div>
      ) : null}
      <div
        role="table"
        aria-label={formatCopy(d.calcLabel, { number: detail.number })}
        className="overflow-hidden rounded-[10px] border border-line"
      >
        {detail.lines.map((line, index) => {
          const range = rangeOf(f, line.periodStart, line.periodEnd);
          const formula =
            line.quantity !== null && line.unitAmount !== null
              ? formatCopy(d.formula, {
                  count: f.number(line.quantity),
                  price: money(line.unitAmount),
                })
              : null;
          return row(
            `line-${index}`,
            <>
              {line.description || copy.invoices.noContent}
              {range || formula ? (
                <CalcSub>
                  {range}
                  {range && formula ? <br /> : null}
                  {formula}
                </CalcSub>
              ) : null}
            </>,
            money(line.amount),
          );
        })}
        {detail.subtotal !== null
          ? row("subtotal", d.subtotal, money(detail.subtotal))
          : null}
        {detail.discount
          ? row("discount", d.discount, money(-detail.discount))
          : null}
        {detail.tax !== null ? row("tax", d.tax, money(detail.tax)) : null}
        {row("total", d.total, money(detail.total), true)}
        {!settled && balance !== 0
          ? row("balance", d.balance, money(-balance))
          : null}
        {!settled && balance !== 0
          ? row("due", d.amountDue, money(detail.amountDue), true)
          : null}
        {detail.creditedAmount > 0
          ? row("credited", d.credited, money(detail.creditedAmount))
          : null}
      </div>
      {detail.linesTruncated ? (
        <p className={cn(NOTE, "text-meta-foreground")}>{d.truncated}</p>
      ) : null}
      <PaymentPart copy={copy} detail={detail} payment={payment} />
      <div className="flex items-center gap-2">
        <button
          type="button"
          disabled={document.state === "preparing"}
          onClick={() => document.onDownload(detail.id)}
          className={BILLING_BTN}
        >
          <BillingGlyph name="download" />
          {document.state === "preparing" ? d.preparing : d.pdf}
        </button>
        {document.state === "failed" ? (
          <span role="alert" className="text-crumb text-danger-text">
            {d.pdfFailed}
          </span>
        ) : null}
      </div>
      <InfoNote>{d.locked}</InfoNote>
    </section>
  );
}

function DetailPart(props: BillingInvoicesProps) {
  const { copy, detail } = props;
  const d = copy.invoices.detail;
  if (detail === null) return null;
  if (detail.status === "ready")
    return (
      <InvoiceDetail
        copy={copy}
        formatters={props.formatters}
        detail={detail.data}
        payment={props.payment}
        document={props.document}
      />
    );
  if (detail.status === "loading")
    return (
      <p role="status" className="m-0 text-compact text-meta-foreground">
        {d.loading}
      </p>
    );
  if (detail.status === "missing")
    return (
      <p role="alert" className="m-0 text-compact text-danger-text">
        {d.missing}
      </p>
    );
  return (
    <div role="alert" className={BOX}>
      <p className={BOX_TEXT}>{d.failed}</p>
      <button
        type="button"
        onClick={props.onRetryDetail}
        className={cn(BILLING_BTN, "self-start")}
      >
        {copy.page.retry}
      </button>
    </div>
  );
}

/** Invoices of the account (Final-Billing `hoa-don`): the list, one invoice, its payment and its document. */
export function BillingInvoicesSurface(props: BillingInvoicesProps) {
  const { copy, formatters: f, links, state } = props;
  const c = copy.invoices;
  const back = (
    <BackLink href={links.overview.href} onNavigate={links.overview.onNavigate}>
      {c.back}
    </BackLink>
  );
  if (state.status !== "ready") {
    return (
      <div className="flex flex-col gap-4">
        {back}
        {state.status === "loading" ? (
          <p role="status" className="m-0 text-compact text-meta-foreground">
            {copy.page.loading}
          </p>
        ) : state.status === "forbidden" ? (
          <div role="status" className={cn(BOX, "max-w-[520px]")}>
            <h3 className={BOX_TITLE}>{c.forbiddenTitle}</h3>
            <p className={BOX_TEXT}>{c.forbiddenBody}</p>
          </div>
        ) : (
          <div role="alert" className={cn(BOX, "max-w-[520px]")}>
            <p className={BOX_TEXT}>{copy.page.error}</p>
            <button
              type="button"
              onClick={props.onRetry}
              className={cn(BILLING_BTN, "self-start")}
            >
              {copy.page.retry}
            </button>
          </div>
        )}
      </div>
    );
  }
  const { invoices, hasMore } = state.data;
  return (
    <div className="flex flex-col gap-4" data-f="billing-invoices">
      {back}
      <PageHead
        id="invs-t"
        title={c.title}
        lede={
          props.accountName
            ? formatCopy(c.lede, { account: props.accountName })
            : c.ledePlain
        }
      />
      <div className="@container">
        <div className="grid grid-cols-1 items-start gap-5 @3xl:grid-cols-[minmax(0,1fr)_392px]">
          <div className="@container flex min-w-0 flex-col items-start gap-3">
            <div
              role="table"
              aria-labelledby="invs-t"
              data-f="list"
              className={cn(CARD, "w-full")}
            >
              <div
                role="row"
                className="hidden h-[37px] grid-cols-[150px_minmax(0,1fr)_112px] @md:grid items-center gap-3 rounded-t-[12px] border-b border-line bg-background px-3.5 text-micro leading-[1.45] font-semibold text-meta-foreground"
              >
                <span role="columnheader">{c.columns.number}</span>
                <span role="columnheader">{c.columns.content}</span>
                <span role="columnheader">{c.columns.status}</span>
              </div>
              {invoices.length === 0 ? (
                <p className="m-0 px-3.5 py-4 text-compact text-meta-foreground">
                  {c.empty}
                </p>
              ) : null}
              {invoices.map((invoice, index) => {
                const selected = invoice.id === props.selectedId;
                const range = rangeOf(
                  f,
                  invoice.periodStart,
                  invoice.periodEnd,
                );
                const others =
                  invoice.lineCount > 1
                    ? formatCopy(c.moreLines, { count: invoice.lineCount - 1 })
                    : null;
                const tag = tagOf(copy, invoice);
                return (
                  <div
                    key={invoice.id}
                    role="row"
                    aria-selected={selected}
                    className={cn(
                      "box-border grid min-h-14 grid-cols-[minmax(0,1fr)_auto] @md:grid-cols-[150px_minmax(0,1fr)_112px] items-center gap-3 border-t border-line px-3.5 py-2 text-compact leading-[1.45]",
                      index === 0 && "border-t-0 @max-md:rounded-t-[11px]",
                      selected && "bg-state-selected",
                    )}
                  >
                    <span role="cell" className="min-w-0">
                      <NavAnchor
                        link={links.invoice(invoice.id)}
                        aria-current={selected ? "true" : undefined}
                        className={cn(MONO, "[overflow-wrap:anywhere]")}
                      >
                        <b className="font-semibold">{invoice.number}</b>
                      </NavAnchor>
                      <small className={SMALL}>
                        {fullDay(utcDay(invoice.issuedAt))}
                      </small>
                    </span>
                    <span
                      role="cell"
                      className="order-last col-span-2 min-w-0 @md:order-none @md:col-span-1"
                    >
                      {invoice.description || c.noContent}
                      {range || others ? (
                        <small className={SMALL}>
                          {[range, others].filter(Boolean).join(" · ")}
                        </small>
                      ) : null}
                    </span>
                    <span role="cell">
                      <Tag tone={tag.tone}>{tag.text}</Tag>
                    </span>
                  </div>
                );
              })}
            </div>
            {hasMore ? (
              <button
                type="button"
                disabled={props.more === "loading"}
                onClick={props.onMore}
                className={BILLING_BTN}
              >
                {props.more === "loading" ? c.loadingMore : c.more}
              </button>
            ) : null}
            {props.more === "failed" ? (
              <p role="alert" className="m-0 text-crumb text-danger-text">
                {c.moreFailed}
              </p>
            ) : null}
          </div>
          <DetailPart {...props} />
        </div>
      </div>
    </div>
  );
}
