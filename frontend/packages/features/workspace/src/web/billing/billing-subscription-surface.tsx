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
  InfoNote,
  Tag,
} from "./billing-parts";
import type { BillingFormatters } from "./billing-models";

/** A trial the account may start now. */
export interface BillingTrialOfferDto {
  readonly planCode: string;
  readonly planName: string;
  readonly days: number;
}

/** The one change the subscription makes by itself: `TrialEnds`, `Renews`, `Cancels` or `Ends`. */
export interface BillingNextChangeDto {
  readonly kind: string;
  readonly at: string;
}

/** The account's subscription as the backend reports it, in one answer. */
export interface BillingSubscriptionDto {
  readonly planCode: string;
  readonly planName: string;
  readonly status: string;
  /** `null` before the account has a stored subscription (it is on the default Free plan). */
  readonly periodStart: string | null;
  readonly periodEnd: string | null;
  readonly trialEndsAt: string | null;
  readonly cancelAtPeriodEnd: boolean;
  readonly paymentFailing: boolean;
  readonly nextChange: BillingNextChangeDto | null;
  readonly trialOffers: readonly BillingTrialOfferDto[];
}

/** How the last trial start went. `used` and `notEligible` are the two refusals the backend names. */
export type BillingTrialState =
  "idle" | "starting" | "failed" | "used" | "notEligible";

export interface BillingSubscriptionSurfaceProps {
  readonly copy: BillingCopy["subscription"];
  readonly formatters: BillingFormatters;
  readonly state: SectionState<BillingSubscriptionDto>;
  readonly trial: BillingTrialState;
  /** The way back from the provider's hosted checkout, when the page was opened from it. */
  readonly checkout?: "success" | "canceled";
  readonly onStartTrial: (planCode: string) => void;
  readonly onRetry: () => void;
}

const STATUS_TONE: Readonly<Record<string, "ok" | "warn" | "acc" | "neutral">> =
  {
    Active: "ok",
    Trialing: "acc",
    PastDue: "warn",
    Unpaid: "warn",
    Incomplete: "warn",
  };

function TrialOffer({
  copy,
  offer,
  trial,
  onStart,
}: {
  copy: BillingCopy["subscription"];
  offer: BillingTrialOfferDto;
  trial: BillingTrialState;
  onStart: (planCode: string) => void;
}) {
  // The confirmation grows in place under the offer: nothing is swapped or moved away.
  const [confirming, setConfirming] = React.useState(false);
  const confirmRef = React.useRef<HTMLButtonElement>(null);
  // Focus moves to the first control of the form that just opened.
  React.useEffect(() => {
    if (confirming) confirmRef.current?.focus();
  }, [confirming]);
  const starting = trial === "starting";
  const values = { plan: offer.planName, days: offer.days };
  const refusal =
    trial === "used"
      ? copy.used
      : trial === "notEligible"
        ? copy.notEligible
        : trial === "failed"
          ? copy.failed
          : null;
  return (
    <div
      role="group"
      aria-label={formatCopy(copy.offerTitle, values)}
      className={cn(BOX, "gap-2")}
    >
      <h4 className={BOX_TITLE}>{formatCopy(copy.offerTitle, values)}</h4>
      <p className={BOX_TEXT}>{formatCopy(copy.offerBody, values)}</p>
      {confirming ? (
        <div className="flex flex-col gap-2 border-t border-line pt-2.5">
          <p className="m-0 text-compact leading-[1.45] font-semibold text-foreground">
            {formatCopy(copy.confirmTitle, values)}
          </p>
          <p className={BOX_TEXT}>{formatCopy(copy.confirmBody, values)}</p>
          <div className="flex gap-2">
            <button
              ref={confirmRef}
              type="button"
              disabled={starting}
              onClick={() => onStart(offer.planCode)}
              className={BILLING_BTN_PRIMARY}
            >
              {starting ? copy.starting : copy.confirm}
            </button>
            <button
              type="button"
              disabled={starting}
              onClick={() => setConfirming(false)}
              className={BILLING_BTN}
            >
              {copy.cancel}
            </button>
          </div>
        </div>
      ) : (
        <button
          type="button"
          onClick={() => setConfirming(true)}
          className={cn(BILLING_BTN, "self-start")}
        >
          {formatCopy(copy.startTrial, values)}
        </button>
      )}
      {refusal ? (
        <p
          role="alert"
          className="m-0 text-crumb font-semibold text-foreground"
        >
          {refusal}
        </p>
      ) : null}
    </div>
  );
}

/**
 * The account's subscription: the plan, its status, the current period, the next change the subscription makes by itself,
 * and a trial the account may start. Everything shown comes from one backend answer; a Free account with no stored
 * subscription shows the plan and no period.
 */
export function BillingSubscriptionSurface({
  copy,
  formatters,
  state,
  trial,
  checkout,
  onStartTrial,
  onRetry,
}: BillingSubscriptionSurfaceProps) {
  if (state.status === "loading") {
    return (
      <p role="status" className="m-0 text-compact text-meta-foreground">
        {copy.loading}
      </p>
    );
  }
  if (state.status === "error") {
    return (
      <div role="alert" className={cn(BOX, "max-w-[560px]")}>
        <p className={BOX_TEXT}>{copy.error}</p>
        <button
          type="button"
          onClick={onRetry}
          className={cn(BILLING_BTN, "self-start")}
        >
          {copy.retry}
        </button>
      </div>
    );
  }

  const data = state.data;
  const day = (iso: string) => formatters.date(iso, { timeZone: "UTC" });
  const status = copy.status[data.status] ?? data.status;
  const next = data.nextChange
    ? formatCopy(copy.next[data.nextChange.kind] ?? "", {
        date: day(data.nextChange.at),
      })
    : null;
  return (
    <section
      aria-label={copy.title}
      className="flex max-w-[560px] flex-col gap-2.5"
    >
      <div className={BOX}>
        <div className="flex items-center gap-2">
          <h3 className={BOX_TITLE}>{copy.title}</h3>
          <span className="grow" />
          <Tag tone={STATUS_TONE[data.status] ?? "neutral"}>{status}</Tag>
        </div>
        <dl className="m-0 grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-compact leading-[1.45]">
          <dt className="text-muted-foreground">{copy.planLabel}</dt>
          <dd className="m-0 font-semibold text-foreground">{data.planName}</dd>
          {data.periodStart && data.periodEnd ? (
            <>
              <dt className="text-muted-foreground">{copy.periodLabel}</dt>
              <dd className="m-0 text-foreground">
                {formatCopy(copy.period, {
                  start: day(data.periodStart),
                  end: day(data.periodEnd),
                })}
              </dd>
            </>
          ) : null}
          {next ? (
            <>
              <dt className="text-muted-foreground">{copy.nextLabel}</dt>
              <dd className="m-0 text-foreground">{next}</dd>
            </>
          ) : null}
        </dl>
      </div>
      {checkout === "canceled" ? (
        <InfoNote>{copy.checkoutCanceled}</InfoNote>
      ) : checkout === "success" ? (
        // The provider confirms the payment by its own message; until the plan changes the page says it is waiting.
        <p
          role="status"
          className="m-0 text-compact leading-[1.45] text-foreground"
        >
          {data.planCode === "free"
            ? copy.checkoutConfirming
            : formatCopy(copy.checkoutDone, { plan: data.planName })}
        </p>
      ) : null}
      {data.status === "Trialing" && data.trialEndsAt ? (
        <InfoNote>
          {formatCopy(copy.trialBanner, { date: day(data.trialEndsAt) })}
        </InfoNote>
      ) : null}
      {data.status === "Expired" || data.status === "Canceled" ? (
        <InfoNote>{copy.endedBanner}</InfoNote>
      ) : null}
      {data.paymentFailing ? <InfoNote>{copy.pastDueBanner}</InfoNote> : null}
      {data.trialOffers.map((offer) => (
        <TrialOffer
          key={offer.planCode}
          copy={copy}
          offer={offer}
          trial={trial}
          onStart={onStartTrial}
        />
      ))}
    </section>
  );
}
