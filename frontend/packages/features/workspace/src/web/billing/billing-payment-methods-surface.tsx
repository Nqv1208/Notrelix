import * as React from "react";
import { cn } from "@notrelix/ui-web";
import { formatCopy } from "../shell/shell-models";
import type { SectionState } from "../home/home-models";
import type { BillingCopy } from "./billing.copy";
import {
  BILLING_BTN,
  BILLING_BTN_PRIMARY,
  BOX,
  BOX_TEXT,
  BOX_TITLE,
  BillingGlyph,
  LNKB,
  Tag,
} from "./billing-parts";

/** A card on file, as the backend reports it: the brand, the last four digits and the expiry, never more. */
export interface BillingPaymentMethodDto {
  readonly id: string;
  /** The provider's brand name in lower case, for example `visa`. */
  readonly brand: string;
  readonly last4: string;
  readonly expiryMonth: number;
  readonly expiryYear: number;
  readonly isDefault: boolean;
  readonly warning: "None" | "ExpiringSoon" | "Expired" | "Declined";
  /** The version a default change is made against. */
  readonly version: number;
}

/** The cards on file, and whether the person may change them (a reader of billing may not). */
export interface BillingPaymentMethodsDto {
  readonly items: readonly BillingPaymentMethodDto[];
  readonly canManage: boolean;
}

/** What the person is waiting for, when something is in flight. `id` names the card of a default change or a removal. */
export type BillingPaymentMethodBusy =
  | { readonly kind: "adding" }
  | { readonly kind: "confirming" }
  | { readonly kind: "default"; readonly id: string }
  | { readonly kind: "remove"; readonly id: string };

/** How the last action ended, in words the page can say. */
export type BillingPaymentMethodNotice =
  keyof BillingCopy["paymentMethods"]["notices"];

export interface BillingPaymentMethodsSurfaceProps {
  readonly copy: BillingCopy["paymentMethods"];
  readonly state: SectionState<BillingPaymentMethodsDto>;
  readonly busy: BillingPaymentMethodBusy | null;
  readonly notice: BillingPaymentMethodNotice | null;
  readonly onAdd: () => void;
  readonly onSetDefault: (method: BillingPaymentMethodDto) => void;
  readonly onRemove: (method: BillingPaymentMethodDto) => void;
  readonly onRetry: () => void;
  /** Set while a card the person entered is not saved yet: saves the same card again. */
  readonly onRetrySave?: (() => void) | undefined;
  /** The page already says that the default card was declined (the past-due banner), so it is not said twice. */
  readonly declineShown?: boolean;
}

const two = (value: number) => String(value).padStart(2, "0");

function cardLabel(
  copy: BillingCopy["paymentMethods"],
  method: BillingPaymentMethodDto,
) {
  const brands: Readonly<Record<string, string>> = copy.brands;
  return formatCopy(copy.card, {
    brand: brands[method.brand] ?? copy.brands.unknown,
    last4: method.last4,
  });
}

function Warning({
  copy,
  method,
}: {
  copy: BillingCopy["paymentMethods"];
  method: BillingPaymentMethodDto;
}) {
  const values = {
    card: cardLabel(copy, method),
    month: two(method.expiryMonth),
    year: method.expiryYear,
  };
  const [title, body] =
    method.warning === "Declined"
      ? [copy.warnDeclinedTitle, copy.warnDeclinedBody]
      : method.warning === "Expired"
        ? [copy.warnExpiredTitle, copy.warnExpiredBody]
        : [copy.warnExpiringTitle, copy.warnExpiringBody];
  return (
    <div
      role="status"
      data-f="banner"
      className="flex items-start gap-3 rounded-[12px] border border-warning-text/40 bg-warning-subtle px-4 py-3.5"
    >
      <BillingGlyph
        name="warn"
        className="mt-px size-[18px] text-warning-text"
      />
      <div className="min-w-0 flex-1">
        <b className="block text-body leading-[1.45] font-[650] text-foreground">
          {formatCopy(title, values)}
        </b>
        <p className="mt-1 mb-0 text-compact leading-[1.5] text-foreground">
          {body}
        </p>
      </div>
    </div>
  );
}

function Row({
  copy,
  method,
  canManage,
  busy,
  onSetDefault,
  onRemove,
}: {
  copy: BillingCopy["paymentMethods"];
  method: BillingPaymentMethodDto;
  canManage: boolean;
  busy: BillingPaymentMethodBusy | null;
  onSetDefault: (method: BillingPaymentMethodDto) => void;
  onRemove: (method: BillingPaymentMethodDto) => void;
}) {
  // The confirmation grows in place under the card: nothing is swapped or moved away.
  const [confirming, setConfirming] = React.useState(false);
  const confirmRef = React.useRef<HTMLButtonElement>(null);
  React.useEffect(() => {
    if (confirming) confirmRef.current?.focus();
  }, [confirming]);
  const label = cardLabel(copy, method);
  const working = busy !== null;
  const removing = busy?.kind === "remove" && busy.id === method.id;
  const makingDefault = busy?.kind === "default" && busy.id === method.id;
  const tag =
    method.warning === "Declined"
      ? copy.tagDeclined
      : method.warning === "Expired"
        ? copy.tagExpired
        : method.warning === "ExpiringSoon"
          ? copy.tagExpiring
          : null;
  return (
    <li className="flex flex-col gap-2 border-t border-line pt-2.5 first:border-t-0 first:pt-0">
      <div className="flex flex-wrap items-center gap-x-3 gap-y-1.5">
        <div className="min-w-0">
          <b className="block text-compact leading-[1.45] font-semibold text-foreground">
            {label}
          </b>
          <small className="block text-crumb text-meta-foreground">
            {formatCopy(copy.expires, {
              month: two(method.expiryMonth),
              year: method.expiryYear,
            })}
          </small>
        </div>
        {method.isDefault ? <Tag tone="acc">{copy.isDefault}</Tag> : null}
        {tag ? <Tag tone="warn">{tag}</Tag> : null}
        <span className="grow" />
        {canManage && !method.isDefault ? (
          <button
            type="button"
            disabled={working}
            onClick={() => onSetDefault(method)}
            aria-label={`${copy.setDefault}: ${label}`}
            className={LNKB}
          >
            {makingDefault ? copy.settingDefault : copy.setDefault}
          </button>
        ) : null}
        {canManage ? (
          <button
            type="button"
            disabled={working || confirming}
            onClick={() => setConfirming(true)}
            aria-label={`${copy.remove}: ${label}`}
            aria-expanded={confirming}
            className={LNKB}
          >
            {copy.remove}
          </button>
        ) : null}
      </div>
      {canManage && confirming ? (
        <div className="flex flex-col gap-2 rounded-[8px] border border-line bg-background px-3 py-2.5">
          <p className="m-0 text-compact leading-[1.45] font-semibold text-foreground">
            {formatCopy(copy.removeTitle, { card: label })}
          </p>
          <p className={BOX_TEXT}>{copy.removeBody}</p>
          <div className="flex gap-2">
            <button
              ref={confirmRef}
              type="button"
              disabled={working}
              onClick={() => onRemove(method)}
              className={BILLING_BTN_PRIMARY}
            >
              {removing ? copy.removing : copy.removeConfirm}
            </button>
            <button
              type="button"
              disabled={working}
              onClick={() => setConfirming(false)}
              className={BILLING_BTN}
            >
              {copy.cancel}
            </button>
          </div>
        </div>
      ) : null}
    </li>
  );
}

/**
 * The cards the account has on file (Final-Billing `Thanh toán` box). A card is entered only on the payment provider's page:
 * "Add" leaves for it and the page confirms the return. The warning banner names the card that expires, has expired or was
 * declined, and says who can fix it. A person who may only read billing sees the cards without any action.
 */
export function BillingPaymentMethodsSurface({
  copy,
  state,
  busy,
  notice,
  onAdd,
  onSetDefault,
  onRemove,
  onRetry,
  onRetrySave,
  declineShown = false,
}: BillingPaymentMethodsSurfaceProps) {
  const methods = state.status === "ready" ? state.data.items : [];
  const canManage = state.status === "ready" && state.data.canManage;
  const warned = methods.find(
    (m) =>
      m.isDefault &&
      m.warning !== "None" &&
      !(declineShown && m.warning === "Declined"),
  );
  const waiting = busy?.kind === "adding" || busy?.kind === "confirming";
  return (
    <section
      aria-labelledby="billing-payment-methods"
      className="flex max-w-[560px] flex-col gap-2.5"
    >
      {warned ? <Warning copy={copy} method={warned} /> : null}
      <div className={cn(BOX)}>
        <h3 id="billing-payment-methods" className={BOX_TITLE}>
          {copy.title}
        </h3>
        {state.status === "loading" ? (
          <p role="status" className={BOX_TEXT}>
            {copy.loading}
          </p>
        ) : state.status === "error" ? (
          <div role="alert" className="flex flex-col gap-2">
            <p className={BOX_TEXT}>{copy.error}</p>
            <button
              type="button"
              onClick={onRetry}
              className={cn(BILLING_BTN, "self-start")}
            >
              {copy.retry}
            </button>
          </div>
        ) : methods.length === 0 ? (
          <p className={BOX_TEXT}>{copy.empty}</p>
        ) : (
          <ul className="m-0 flex list-none flex-col gap-2.5 p-0">
            {methods.map((method) => (
              <Row
                key={method.id}
                copy={copy}
                method={method}
                canManage={canManage}
                busy={busy}
                onSetDefault={onSetDefault}
                onRemove={onRemove}
              />
            ))}
          </ul>
        )}
        {canManage ? (
          <button
            type="button"
            disabled={busy !== null}
            onClick={onAdd}
            className={cn(BILLING_BTN, "self-start")}
          >
            {busy?.kind === "adding"
              ? copy.adding
              : busy?.kind === "confirming"
                ? copy.confirming
                : methods.length === 0
                  ? copy.add
                  : copy.addAnother}
          </button>
        ) : null}
        {state.status === "ready" && !waiting ? (
          <p className={BOX_TEXT}>{canManage ? copy.addNote : copy.readOnly}</p>
        ) : null}
        {notice ? (
          <p
            role={
              notice === "added" || notice === "canceled" ? "status" : "alert"
            }
            className="m-0 text-crumb font-semibold text-foreground"
          >
            {copy.notices[notice]}
          </p>
        ) : null}
        {onRetrySave ? (
          <button
            type="button"
            disabled={busy !== null}
            onClick={onRetrySave}
            className={cn(BILLING_BTN, "self-start")}
          >
            {copy.saveAgain}
          </button>
        ) : null}
      </div>
    </section>
  );
}
