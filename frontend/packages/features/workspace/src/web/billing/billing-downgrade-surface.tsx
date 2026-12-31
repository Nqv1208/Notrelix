import { cn } from "@notrelix/ui-web";
import { formatCopy } from "../shell/shell-models";
import type { SectionState } from "../home/home-models";
import type { BillingCopy } from "./billing.copy";
import {
  BackLink,
  BILLING_BTN,
  BILLING_BTN_PRIMARY,
  BOX,
  BOX_TEXT,
  PageHead,
} from "./billing-parts";
import {
  BillingEndEffects,
  type BillingEndPreviewDto,
} from "./billing-end-effects";
import {
  moneyLabel,
  type BillingFormatters,
  type BillingLink,
} from "./billing-models";
import type {
  BillingPlanOptionDto,
  BillingSubscriptionChangeUi,
} from "./billing-subscription-surface";

export interface BillingDowngradeProps {
  readonly copy: BillingCopy;
  readonly formatters: BillingFormatters;
  readonly back: BillingLink;
  /** `unavailable` when the plan asked for is not one the account may move to now. */
  readonly state: SectionState<{
    readonly currentName: string;
    readonly periodEnd: string;
    readonly option: BillingPlanOptionDto | null;
  }>;
  readonly preview: SectionState<BillingEndPreviewDto>;
  readonly change: BillingSubscriptionChangeUi;
  readonly onConfirm: () => void;
  readonly onRetry: () => void;
  readonly onRetryPreview: () => void;
}

/** A move to a lower paid plan at the period end (Final-Billing `ha-goi`): when, the price, what will not fit, and the request. */
export function BillingDowngradeSurface({
  copy,
  formatters,
  back,
  state,
  preview,
  change,
  onConfirm,
  onRetry,
  onRetryPreview,
}: BillingDowngradeProps) {
  const c = copy.subscription.end.lower;
  const backLink = (
    <BackLink href={back.href} onNavigate={back.onNavigate}>
      {c.back}
    </BackLink>
  );
  if (state.status !== "ready" || !state.data.option) {
    return (
      <div className="flex flex-col gap-4">
        {backLink}
        {state.status === "loading" ? (
          <p role="status" className="m-0 text-compact text-meta-foreground">
            {copy.subscription.loading}
          </p>
        ) : state.status === "error" ? (
          <div role="alert" className={cn(BOX, "max-w-[560px]")}>
            <p className={BOX_TEXT}>{copy.subscription.error}</p>
            <button
              type="button"
              onClick={onRetry}
              className={cn(BILLING_BTN, "self-start")}
            >
              {copy.subscription.retry}
            </button>
          </div>
        ) : (
          <p role="status" className="m-0 text-compact text-foreground">
            {c.unavailable}
          </p>
        )}
      </div>
    );
  }

  const { option, currentName, periodEnd } = state.data;
  const values = {
    plan: option.planName,
    current: currentName,
    date: formatters.date(periodEnd, { timeZone: "UTC" }),
    price: moneyLabel(formatters, copy.money, option.priceAmount),
  };
  const sending = change === "sending";
  const checking = preview.status === "loading";
  const notice =
    change === "idle" || change === "sending"
      ? null
      : copy.subscription.end.notices[change];
  return (
    <div
      data-f="billing-downgrade"
      className="flex max-w-[560px] flex-col gap-4"
    >
      {backLink}
      <PageHead
        id="dg-t"
        title={formatCopy(c.title, values)}
        lede={formatCopy(c.body, values)}
      />
      <div className={BOX}>
        <BillingEndEffects
          copy={{
            ...copy.subscription.end.effects,
            loading: c.checking,
            error: c.checkFailed,
          }}
          formatters={formatters}
          state={preview}
          onRetry={onRetryPreview}
        />
      </div>
      <button
        type="button"
        disabled={sending}
        aria-disabled={checking || undefined}
        onClick={checking ? undefined : onConfirm}
        className={cn(
          BILLING_BTN_PRIMARY,
          "self-start aria-disabled:cursor-progress aria-disabled:opacity-70",
        )}
      >
        {sending ? c.sending : c.confirm}
      </button>
      {notice ? (
        <p
          role="alert"
          className="m-0 text-crumb font-semibold text-foreground"
        >
          {notice}
        </p>
      ) : null}
    </div>
  );
}
