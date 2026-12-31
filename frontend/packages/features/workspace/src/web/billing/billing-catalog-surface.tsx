import * as React from "react";
import { cn } from "@notrelix/ui-web";
import type { FeatureAvailabilityCopy } from "../unavailable/feature-availability.copy";
import { formatCopy } from "../shell/shell-models";
import type { SectionState } from "../home/home-models";
import {
  BILLING_BTN,
  BILLING_BTN_SM_PRIMARY,
  BackLink,
  BOX,
  BOX_TEXT,
  OperationNote,
  PageHead,
  Tag,
  type BillingOperationUi,
} from "./billing-parts";
import type { BillingFormatters, BillingLink } from "./billing-models";

/** One capability limit of a plan revision; `limit` is `null` when the plan has no cap. */
export interface BillingCatalogLimitDto {
  readonly code: string;
  readonly isUnlimited: boolean;
  readonly limit: number | null;
}

/** A plan revision as the catalog lists it. The price is per member per `period`. */
export interface BillingCatalogPlanDto {
  readonly code: string;
  readonly name: string;
  readonly tier: string;
  readonly revision: number;
  readonly price: {
    readonly amount: number;
    readonly currency: string;
    readonly period: string;
  };
  /** Priced by contract: no list price, the account asks sales. */
  readonly contractPriced: boolean;
  readonly limits: readonly BillingCatalogLimitDto[];
}

export interface BillingCatalogDto {
  /** The revision the account is on: it keeps its price when a newer revision is listed. */
  readonly current: BillingCatalogPlanDto;
  readonly plans: readonly BillingCatalogPlanDto[];
  /** When the account's open contact-sales request was made; `null` when there is none. */
  readonly salesRequestedAt: string | null;
}

export type BillingContactState = "idle" | "sending" | "failed";

export interface BillingCatalogSurfaceProps {
  readonly copy: FeatureAvailabilityCopy;
  readonly formatters: BillingFormatters;
  readonly back: BillingLink;
  readonly state: SectionState<BillingCatalogDto>;
  readonly contact: BillingContactState;
  readonly onContactSales: () => void;
  /** The reader sees billing without managing it: nothing here asks sales or starts a checkout. */
  readonly readOnly?: boolean;
  /** Where the checkout of a paid plan stands; omitted when the page offers no checkout. */
  readonly checkout?: BillingOperationUi;
  /** Starts the checkout of the plan with this catalog code. */
  readonly onSubscribe?: (planCode: string) => void;
  /** The members a paid plan is billed for; omitted while the number is not known. */
  readonly memberCount?: number;
  readonly onRetry: () => void;
}

const CELL = "border-t border-line px-3.5 py-2.5 text-left align-top";
const CUR = "bg-state-selected";
const SMALL =
  "block text-caption tracking-normal font-normal leading-[1.45] text-meta-foreground";
const KNOWN_ORDER = [
  "MEMBER_SEAT",
  "GUEST_SEAT",
  "WORKSPACE_COUNT",
  "STORAGE_GB",
  "AUTOMATION_RULE",
  "CONNECTION_COUNT",
  "CUSTOM_ROLES",
  "SSO",
  "SCIM",
];

/** The capabilities any listed plan defines: the known ones in a fixed order, then any the catalog added. */
export function catalogCapabilityCodes(
  plans: readonly BillingCatalogPlanDto[],
): string[] {
  const seen = new Set(plans.flatMap((p) => p.limits.map((l) => l.code)));
  const known = KNOWN_ORDER.filter((code) => seen.has(code));
  const extra = [...seen].filter((code) => !KNOWN_ORDER.includes(code)).sort();
  return [...known, ...extra];
}

/** The columns: the catalog's plans with the account's own revision in place of its family's newest. */
export function catalogColumns(
  data: BillingCatalogDto,
): BillingCatalogPlanDto[] {
  const columns = data.plans.map((plan) =>
    plan.code === data.current.code ? data.current : plan,
  );
  return columns.some((plan) => plan.code === data.current.code)
    ? columns
    : [data.current, ...columns];
}

/** Compare plans on the real catalog (Final-Billing `so-sanh-goi`): one column per plan, one row per capability. */
export function BillingCatalogSurface(props: BillingCatalogSurfaceProps) {
  const { copy, formatters: f, back, state } = props;
  const c = copy.billing.compare;
  const backLink = (
    <BackLink href={back.href} onNavigate={back.onNavigate}>
      {c.back}
    </BackLink>
  );
  if (state.status !== "ready") {
    return (
      <div className="flex flex-col gap-4">
        {backLink}
        {state.status === "loading" ? (
          <p role="status" className="m-0 text-compact text-meta-foreground">
            {c.loading}
          </p>
        ) : (
          <div role="alert" className={cn(BOX, "max-w-[520px]")}>
            <p className={BOX_TEXT}>{c.error}</p>
            <button
              type="button"
              onClick={props.onRetry}
              className={cn(BILLING_BTN, "self-start")}
            >
              {copy.billing.retry}
            </button>
          </div>
        )}
      </div>
    );
  }

  const data = state.data;
  const columns = catalogColumns(data);
  const codes = catalogCapabilityCodes(columns);
  const isCur = (plan: BillingCatalogPlanDto) =>
    plan.code === data.current.code;
  const money = (amount: number) =>
    formatCopy(c.money, { amount: f.number(amount) });
  const listed = (plan: BillingCatalogPlanDto) =>
    data.plans.find((p) => p.code === plan.code);
  const limitText = (code: string, plan: BillingCatalogPlanDto) => {
    const limit = plan.limits.find((l) => l.code === code);
    if (!limit) return c.notIncluded;
    if (limit.isUnlimited || limit.limit === null) return c.unlimited;
    return formatCopy(code === "STORAGE_GB" ? c.limitGb : c.limitCount, {
      count: f.number(limit.limit),
    });
  };
  const requestedDay = data.salesRequestedAt
    ? f.date(Date.parse(data.salesRequestedAt), {
        day: "2-digit",
        month: "2-digit",
        year: "numeric",
      })
    : null;

  return (
    <div className="flex flex-col gap-4" data-f="billing-catalog">
      {backLink}
      <PageHead id="cmp-t" title={c.title} lede={c.lede} />
      {/* On a phone the plans do not fit beside each other: the table keeps its columns and scrolls. */}
      <div className="overflow-x-auto">
        <table
          aria-labelledby="cmp-t"
          data-f="cmp"
          className="min-w-[560px] w-full table-fixed border-separate border-spacing-0 rounded-[12px] border border-line bg-popover text-compact leading-[1.45] dark:bg-card"
        >
          <colgroup>
            <col style={{ width: 196 }} />
            {columns.map((plan) => (
              <col key={plan.code} />
            ))}
          </colgroup>
          <thead>
            <tr>
              <th scope="col" className="px-3.5 pt-3.5 pb-3 text-left">
                <span className="sr-only">{c.criterion}</span>
              </th>
              {columns.map((plan) => (
                <th
                  key={plan.code}
                  scope="col"
                  className={cn(
                    "px-3.5 pt-3.5 pb-3 text-left text-item-heading leading-[1.45] font-[650]",
                    isCur(plan) && CUR,
                  )}
                >
                  {plan.name}
                  {isCur(plan) ? (
                    <Tag tone="acc" className="ml-1.5 align-[1px]">
                      {c.current}
                    </Tag>
                  ) : null}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            <tr>
              <th
                scope="row"
                className={cn(CELL, "font-medium text-muted-foreground")}
              >
                {c.price}
              </th>
              {columns.map((plan) => {
                const newest = listed(plan);
                const moved =
                  isCur(plan) &&
                  newest !== undefined &&
                  newest.price.amount !== plan.price.amount;
                return (
                  <td key={plan.code} className={cn(CELL, isCur(plan) && CUR)}>
                    {plan.contractPriced ? (
                      <>
                        <b className="font-[650]">{c.contract}</b>
                        <small className={SMALL}>{c.contractNote}</small>
                      </>
                    ) : plan.price.amount === 0 ? (
                      <b className="font-[650]">{c.free}</b>
                    ) : (
                      <>
                        <b className="font-[650]">{money(plan.price.amount)}</b>
                        <small className={SMALL}>{c.perMember}</small>
                      </>
                    )}
                    {moved ? (
                      <small className={SMALL}>
                        {formatCopy(c.listPrice, {
                          price: money(newest.price.amount),
                        })}
                      </small>
                    ) : null}
                  </td>
                );
              })}
            </tr>
            {codes.map((code) => (
              <tr key={code}>
                <th
                  scope="row"
                  className={cn(CELL, "font-medium text-muted-foreground")}
                >
                  {copy.billing.capabilities[code] ?? code}
                </th>
                {columns.map((plan) => (
                  <td
                    key={plan.code}
                    className={cn(
                      CELL,
                      isCur(plan) && CUR,
                      !plan.limits.some((l) => l.code === code) &&
                        "text-meta-foreground",
                    )}
                  >
                    {limitText(code, plan)}
                  </td>
                ))}
              </tr>
            ))}
          </tbody>
          <tfoot>
            <tr>
              <th scope="row" className={cn(CELL, "pt-3 pb-3.5")}>
                <span className="sr-only">{c.criterion}</span>
              </th>
              {columns.map((plan) => (
                <td
                  key={plan.code}
                  className={cn(CELL, "pt-3 pb-3.5", isCur(plan) && CUR)}
                >
                  {isCur(plan) ? (
                    <Tag tone="acc">{c.current}</Tag>
                  ) : props.onSubscribe &&
                    !plan.contractPriced &&
                    plan.price.amount > 0 &&
                    data.current.price.amount === 0 ? (
                    <>
                      <button
                        type="button"
                        disabled={
                          props.checkout === "pending" ||
                          props.checkout === "redirecting"
                        }
                        onClick={() => props.onSubscribe?.(plan.code)}
                        className={BILLING_BTN_SM_PRIMARY}
                      >
                        {props.checkout === "pending"
                          ? c.subscribing
                          : props.checkout === "redirecting"
                            ? c.redirecting
                            : c.subscribe}
                      </button>
                      {props.memberCount !== undefined ? (
                        <small className={cn(SMALL, "mt-1.5")}>
                          {formatCopy(c.membersNow, {
                            count: f.number(Math.max(props.memberCount, 1)),
                            amount: money(
                              plan.price.amount *
                                Math.max(props.memberCount, 1),
                            ),
                          })}
                        </small>
                      ) : null}
                      <OperationNote
                        state={props.checkout ?? "idle"}
                        words={{
                          failed: c.subscribeFailed,
                          unknown: c.subscribeUnknown,
                          alreadySubscribed: c.subscribed,
                          noCustomer: c.subscribeFailed,
                        }}
                      />
                    </>
                  ) : plan.contractPriced && requestedDay ? (
                    <small role="status" className={SMALL}>
                      {formatCopy(c.contactRequested, { day: requestedDay })}
                    </small>
                  ) : plan.contractPriced && !props.readOnly ? (
                    <>
                      <button
                        type="button"
                        disabled={props.contact === "sending"}
                        onClick={props.onContactSales}
                        className={BILLING_BTN_SM_PRIMARY}
                      >
                        {props.contact === "sending"
                          ? c.contactSending
                          : c.contactSales}
                      </button>
                      {props.contact === "failed" ? (
                        <small role="alert" className={cn(SMALL, "mt-1.5")}>
                          {c.contactFailed}
                        </small>
                      ) : null}
                    </>
                  ) : null}
                </td>
              ))}
            </tr>
          </tfoot>
        </table>
      </div>
      <p className="m-0 text-caption tracking-normal leading-[1.5] text-meta-foreground">
        {c.note}
      </p>
    </div>
  );
}
