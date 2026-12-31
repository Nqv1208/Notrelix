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
  NavAnchor,
  Tag,
} from "./billing-parts";
import {
  BillingEndEffects,
  type BillingEndPreviewDto,
} from "./billing-end-effects";
import {
  moneyLabel,
  monthYear,
  type BillingFormatters,
  type BillingLink,
} from "./billing-models";
import type { BillingOverdueDto } from "./billing-past-due-banner";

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

/**
 * How the subscription may end, as the reader may act on it: `canCancel` and `canResume` are true only when the request would be
 * accepted now. `pendingChange` is a change the payment provider has not reported yet.
 */
export interface BillingCancellationDto {
  readonly canManage: boolean;
  readonly canCancel: boolean;
  readonly canResume: boolean;
  readonly pendingChange: "Cancel" | "Resume" | null;
}

/** A lower paid plan the account may move to, priced per member and month. */
export interface BillingPlanOptionDto {
  readonly planCode: string;
  readonly planName: string;
  readonly priceAmount: number;
  readonly currency: string;
}

/**
 * Moving to a lower paid plan at the period end. `options` is empty when there is none or a request would not be accepted now;
 * `scheduled` is a move the payment provider confirmed, and `pendingChange` one it has not answered yet.
 */
export interface BillingDowngradeStateDto {
  readonly options: readonly BillingPlanOptionDto[];
  readonly scheduled: (BillingPlanOptionDto & { readonly at: string }) | null;
  readonly canCancel: boolean;
  readonly pendingChange: "Schedule" | "Cancel" | null;
}

/** The account's subscription as the backend reports it, in one answer. */
export interface BillingManagerDto {
  readonly userId: string;
  readonly name: string;
  /** An Owner of the workspace; otherwise a holder of a role that manages billing. */
  readonly isOwner: boolean;
  /** When the role was given; `null` for an Owner. */
  readonly since: string | null;
}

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
  /** The version a cancellation or its withdrawal is asked against. */
  readonly version: number;
  readonly cancellation: BillingCancellationDto;
  /** Set while a payment is overdue. */
  readonly overdue: BillingOverdueDto | null;
  readonly downgrade: BillingDowngradeStateDto;
  /** Who may manage billing from this workspace: whom a reader without that right asks. */
  readonly managers: readonly BillingManagerDto[];
}

/** How the last trial start went. `used` and `notEligible` are the two refusals the backend names. */
export type BillingTrialState =
  "idle" | "starting" | "failed" | "used" | "notEligible";

/** How the last request to cancel or keep the subscription went; the named ends are what the backend refused it with. */
export type BillingSubscriptionChangeUi =
  "idle" | "sending" | keyof BillingCopy["subscription"]["end"]["notices"];

export interface BillingSubscriptionSurfaceProps {
  readonly copy: BillingCopy["subscription"];
  readonly formatters: BillingFormatters;
  readonly state: SectionState<BillingSubscriptionDto>;
  readonly trial: BillingTrialState;
  /** The way back from the provider's hosted checkout, when the page was opened from it. */
  readonly checkout?: "success" | "canceled";
  readonly onStartTrial: (planCode: string) => void;
  readonly change: BillingSubscriptionChangeUi;
  /** What will not fit after the plan ends; asked for with `onAskEnd` when the person opens the cancellation. */
  readonly endPreview: SectionState<BillingEndPreviewDto>;
  readonly onAskEnd: () => void;
  readonly onCancel: () => void;
  readonly onKeep: () => void;
  readonly onRetry: () => void;
  /** The page where a move to the lower plan is checked and scheduled. */
  readonly lowerPlanLink: (planCode: string) => BillingLink;
  /** Takes back the scheduled move. */
  readonly onKeepPlan: () => void;
  readonly money: string;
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

const NOTE =
  "m-0 text-crumb leading-[1.55] font-semibold text-foreground outline-none";

/**
 * Ending the paid subscription when its period ends, and taking that back. The payment provider makes the change, so the page
 * says that it waits until the provider reported it. Draws nothing for an account with no paid subscription.
 */
function EndOfSubscription({
  copy,
  formatters,
  data,
  date,
  change,
  preview,
  onAskEnd,
  onCancel,
  onKeep,
}: {
  copy: BillingCopy["subscription"]["end"];
  formatters: BillingFormatters;
  data: BillingSubscriptionDto;
  date: string;
  change: BillingSubscriptionChangeUi;
  preview: SectionState<BillingEndPreviewDto>;
  onAskEnd: () => void;
  onCancel: () => void;
  onKeep: () => void;
}) {
  const { canManage, canCancel, canResume, pendingChange } = data.cancellation;
  // The confirmation grows in place under the subscription: nothing is swapped or moved away.
  const [confirming, setConfirming] = React.useState(false);
  const openRef = React.useRef<HTMLButtonElement>(null);
  const confirmRef = React.useRef<HTMLButtonElement>(null);
  const statusRef = React.useRef<HTMLParagraphElement>(null);
  const wasConfirming = React.useRef(false);
  // Focus goes to the form that opened, back to its button, or to the words that replaced both.
  React.useEffect(() => {
    if (confirming) confirmRef.current?.focus();
    else if (wasConfirming.current)
      (openRef.current ?? statusRef.current)?.focus();
    wasConfirming.current = confirming;
  }, [confirming]);
  const sending = change === "sending";
  // The answer comes before the decision; a read that failed does not hold the cancellation back.
  const checking = preview.status === "loading";
  const asked = pendingChange !== null || data.cancelAtPeriodEnd;
  React.useEffect(() => {
    if (asked) setConfirming(false);
  }, [asked]);

  const paid = data.planCode !== "free" && data.status !== "Trialing";
  if (!paid && !data.cancelAtPeriodEnd) return null;
  const values = { plan: data.planName, date };
  const notice =
    change === "idle" || change === "sending" ? null : copy.notices[change];

  return (
    <div className="flex flex-col gap-2 border-t border-line pt-2.5">
      {data.cancelAtPeriodEnd ? (
        <p ref={statusRef} tabIndex={-1} role="status" className={NOTE}>
          {formatCopy(copy.scheduled, values)}
        </p>
      ) : null}
      {pendingChange !== null ? (
        <p
          ref={data.cancelAtPeriodEnd ? undefined : statusRef}
          tabIndex={-1}
          role="status"
          className={NOTE}
        >
          {pendingChange === "Cancel" ? copy.waitingCancel : copy.waitingResume}
        </p>
      ) : canResume ? (
        <button
          type="button"
          disabled={sending}
          onClick={onKeep}
          className={cn(BILLING_BTN_PRIMARY, "self-start")}
        >
          {sending ? copy.sending : formatCopy(copy.keep, values)}
        </button>
      ) : canCancel && confirming ? (
        <div role="group" aria-label={formatCopy(copy.title, values)}>
          <p className="m-0 text-compact leading-[1.45] font-semibold text-foreground">
            {formatCopy(copy.title, values)}
          </p>
          <p className={cn(BOX_TEXT, "mt-1")}>
            {formatCopy(copy.body, values)}
          </p>
          {data.downgrade.scheduled ? (
            <p className={cn(BOX_TEXT, "mt-1")}>
              {formatCopy(copy.lower.dropped, {
                plan: data.downgrade.scheduled.planName,
              })}
            </p>
          ) : null}
          <BillingEndEffects
            copy={copy.effects}
            formatters={formatters}
            state={preview}
            onRetry={onAskEnd}
          />
          <div className="mt-2 flex flex-wrap gap-2">
            <button
              ref={confirmRef}
              type="button"
              disabled={sending}
              aria-disabled={checking || undefined}
              onClick={checking ? undefined : onCancel}
              className={cn(
                BILLING_BTN_PRIMARY,
                "aria-disabled:cursor-progress aria-disabled:opacity-70",
              )}
            >
              {sending ? copy.sending : copy.confirm}
            </button>
            <button
              type="button"
              disabled={sending}
              onClick={() => setConfirming(false)}
              className={BILLING_BTN}
            >
              {copy.back}
            </button>
          </div>
        </div>
      ) : canCancel ? (
        <button
          ref={openRef}
          type="button"
          onClick={() => {
            onAskEnd();
            setConfirming(true);
          }}
          className={cn(BILLING_BTN, "self-start")}
        >
          {copy.action}
        </button>
      ) : !canManage ? (
        <p className={BOX_TEXT}>{copy.askOwner}</p>
      ) : data.nextChange?.kind === "Ends" ? (
        <p className={BOX_TEXT}>{copy.arranged}</p>
      ) : null}
      {notice && pendingChange === null ? (
        <p role="alert" className={NOTE}>
          {notice}
        </p>
      ) : null}
    </div>
  );
}

/**
 * A move to a lower paid plan: the scheduled one with its way back, or the plans the account may move to. Draws nothing when
 * there is neither.
 */
function LowerPlan({
  copy,
  money,
  formatters,
  data,
  change,
  link,
  onKeepPlan,
}: {
  copy: BillingCopy["subscription"]["end"];
  money: string;
  formatters: BillingFormatters;
  data: BillingSubscriptionDto;
  change: BillingSubscriptionChangeUi;
  link: (planCode: string) => BillingLink;
  onKeepPlan: () => void;
}) {
  const { options, scheduled, canCancel, pendingChange } = data.downgrade;
  if (!scheduled && options.length === 0 && pendingChange === null) return null;
  const c = copy.lower;
  const sending = change === "sending";
  const notice =
    change === "idle" || change === "sending" ? null : copy.notices[change];
  return (
    <div className="flex flex-col gap-2 border-t border-line pt-2.5">
      {scheduled ? (
        <>
          <p role="status" className={NOTE}>
            {formatCopy(c.scheduled, {
              plan: scheduled.planName,
              date: formatters.date(scheduled.at, { timeZone: "UTC" }),
              price: moneyLabel(formatters, money, scheduled.priceAmount),
            })}
          </p>
          <p className={BOX_TEXT}>{c.portal}</p>
        </>
      ) : null}
      {pendingChange !== null ? (
        <p role="status" className={NOTE}>
          {pendingChange === "Schedule" ? c.waitingSchedule : c.waitingCancel}
        </p>
      ) : canCancel ? (
        <button
          type="button"
          disabled={sending}
          onClick={onKeepPlan}
          className={cn(BILLING_BTN, "self-start")}
        >
          {sending ? c.sending : formatCopy(c.keep, { plan: data.planName })}
        </button>
      ) : null}
      {options.map((option) => (
        <NavAnchor
          key={option.planCode}
          link={link(option.planCode)}
          className={cn(BILLING_BTN, "self-start")}
        >
          {formatCopy(c.action, { plan: option.planName })}
        </NavAnchor>
      ))}
      {notice && pendingChange === null && data.cancelAtPeriodEnd === false ? (
        <p role="alert" className={NOTE}>
          {notice}
        </p>
      ) : null}
    </div>
  );
}

/**
 * The account's subscription: the plan, its status, the current period, the next change the subscription makes by itself,
 * a cancellation at the period end, and a trial the account may start. Everything shown comes from one backend answer; a Free account with no stored
 * subscription shows the plan and no period.
 */
export function BillingSubscriptionSurface({
  copy,
  formatters,
  state,
  trial,
  checkout,
  onStartTrial,
  change,
  endPreview,
  onAskEnd,
  onCancel,
  onKeep,
  onRetry,
  lowerPlanLink,
  onKeepPlan,
  money,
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
        <LowerPlan
          copy={copy.end}
          money={money}
          formatters={formatters}
          data={data}
          change={change}
          link={lowerPlanLink}
          onKeepPlan={onKeepPlan}
        />
        <EndOfSubscription
          copy={copy.end}
          formatters={formatters}
          data={data}
          date={data.periodEnd ? day(data.periodEnd) : ""}
          change={change}
          preview={endPreview}
          onAskEnd={onAskEnd}
          onCancel={onCancel}
          onKeep={onKeep}
        />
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
      {data.cancellation.canManage
        ? data.trialOffers.map((offer) => (
            <TrialOffer
              key={offer.planCode}
              copy={copy}
              offer={offer}
              trial={trial}
              onStart={onStartTrial}
            />
          ))
        : null}
      {data.managers.length > 0 ? (
        <div role="group" aria-label={copy.managers.title} className={BOX}>
          <h3 className={BOX_TITLE}>{copy.managers.title}</h3>
          {data.cancellation.canManage ? null : (
            <p className={BOX_TEXT}>{copy.managers.viewOnly}</p>
          )}
          <ul className="m-0 flex list-none flex-col gap-1 p-0 text-compact leading-[1.45]">
            {data.managers.map((manager) => (
              <li key={manager.userId} className="flex gap-2">
                <span className="font-semibold text-foreground">
                  {manager.name}
                </span>
                <span className="text-meta-foreground">
                  {manager.isOwner
                    ? copy.managers.owner
                    : manager.since
                      ? formatCopy(copy.managers.roleSince, {
                          month: monthYear(manager.since),
                        })
                      : copy.managers.role}
                </span>
              </li>
            ))}
          </ul>
        </div>
      ) : null}
    </section>
  );
}
