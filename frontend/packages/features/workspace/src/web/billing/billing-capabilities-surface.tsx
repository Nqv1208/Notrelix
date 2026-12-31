import type * as React from "react";
import { cn } from "@notrelix/ui-web";
import type { FeatureAvailabilityCopy } from "../unavailable/feature-availability.copy";
import { formatCopy } from "../shell/shell-models";
import type { BillingFormatters, BillingLink } from "./billing-models";
import {
  BILLING_BTN,
  LNKB,
  NavAnchor,
  BOX,
  BOX_TEXT,
  BOX_TITLE,
  CARD,
  InfoNote,
  Meter,
  OperationNote,
  PageHead,
  type BillingOperationUi,
} from "./billing-parts";

/** One capability the workspace's billing grants, as the backend reports it. */
export interface BillingCapabilityDto {
  readonly code: string;
  readonly isGranted: boolean;
  readonly isUnlimited: boolean;
  /** `null` when unlimited or not granted. */
  readonly limit: number | null;
  readonly used: number;
  /** `null` when unlimited. */
  readonly remaining: number | null;
}

export type BillingCapabilitiesState =
  | { readonly status: "loading" }
  | { readonly status: "error" }
  | { readonly status: "forbidden" }
  | {
      readonly status: "ready";
      readonly data: readonly BillingCapabilityDto[];
    };

/** The successful automation runs of a month. There is no limit on them: the number is shown only. */
export interface BillingUsageDto {
  readonly periodStart: string;
  readonly runs: number;
  /** The workspaces the reader belongs to, then one line without a name for all the others. */
  readonly workspaces: readonly {
    readonly name: string | null;
    readonly workspaceCount: number;
    readonly used: number;
    readonly memberCount: number;
    readonly storageBytes: number;
  }[];
}

export type BillingUsageState =
  | { readonly status: "loading" }
  | { readonly status: "error" }
  | { readonly status: "ready"; readonly data: BillingUsageDto };

/** The plan the account is on. Changing it is the platform operator's, never a tenant's. */
export interface BillingPlanCardState {
  readonly currentCode: string;
  readonly currentName: string;
  /** The price the account was sold, per member per month; `null` while it is not known. */
  readonly priceAmount?: number | null;
  /** Priced by contract: the card says so instead of a price. */
  readonly contractPriced?: boolean;
}

export interface BillingCapabilitiesSurfaceProps {
  readonly copy: FeatureAvailabilityCopy;
  readonly state: BillingCapabilitiesState;
  readonly onRetry: () => void;
  /** Whom a reader without the right asks, by name. */
  readonly askNames?: readonly string[];
  /** The plan card; omitted while the plan is not known. */
  readonly plan?: BillingPlanCardState;
  /** What needs attention before anything else (an overdue payment), drawn under the head like the board's banner. */
  readonly notice?: React.ReactNode;
  /** This month's automation runs; omitted when the page does not read them. */
  readonly usage?: BillingUsageState;
  readonly onRetryUsage?: () => void;
  /** The subscription section, drawn under the plan card when the capabilities are shown. */
  readonly subscription?: React.ReactNode;
  /** Where "Compare plans" goes; the link is left out when there is none. */
  readonly compare?: BillingLink;
  /** Where the account's invoices are; the link is left out when there is none. */
  readonly invoices?: BillingLink;
  readonly formatters?: BillingFormatters;
  /** Opens the provider's billing portal; the button shows only on a paid or contract plan. */
  readonly portal?: {
    readonly state: BillingOperationUi;
    readonly onOpen: () => void;
  };
}

const STORAGE_CODE = "STORAGE_GB";

function Row({
  copy,
  item,
}: {
  copy: FeatureAvailabilityCopy["billing"];
  item: BillingCapabilityDto;
}) {
  const name = copy.capabilities[item.code] ?? item.code;
  const limit = item.limit;
  const full = item.isGranted && limit !== null && item.used >= limit;
  const isStorage = item.code === STORAGE_CODE;
  const detail = !item.isGranted
    ? copy.notGranted
    : item.isUnlimited || limit === null
      ? copy.unlimited
      : formatCopy(isStorage ? copy.usedGb : copy.used, {
          used: item.used,
          limit,
        });
  return (
    <li className={cn(CARD, "flex flex-col gap-2 p-3.5")}>
      <div className="flex items-baseline gap-3">
        <span className="text-compact leading-[1.45] font-semibold text-foreground">
          {name}
        </span>
        <span className="grow" />
        <span className="text-crumb text-meta-foreground">{detail}</span>
      </div>
      {item.isGranted && limit !== null ? (
        <Meter
          max={limit}
          now={Math.min(item.used, limit)}
          label={name}
          segments={[
            {
              share: limit === 0 ? 0 : Math.min(100, (item.used / limit) * 100),
              tone: "one",
            },
          ]}
        />
      ) : null}
      {item.isGranted && item.isUnlimited ? (
        <span className="text-crumb text-meta-foreground">
          {formatCopy(isStorage ? copy.usedUnlimitedGb : copy.usedUnlimited, {
            used: item.used,
          })}
        </span>
      ) : null}
      {full ? (
        <span className="text-crumb font-semibold text-foreground">
          {copy.full}
        </span>
      ) : item.isGranted && item.remaining !== null ? (
        <span className="text-crumb text-meta-foreground">
          {formatCopy(isStorage ? copy.remainingGb : copy.remaining, {
            count: item.remaining,
          })}
        </span>
      ) : null}
    </li>
  );
}

function PlanCard({
  copy,
  plan,
  compare,
  invoices,
  formatters,
  portal,
}: {
  copy: FeatureAvailabilityCopy["billing"];
  plan: BillingPlanCardState;
  compare?: BillingLink;
  invoices?: BillingLink;
  formatters?: BillingFormatters;
  portal?: BillingCapabilitiesSurfaceProps["portal"];
}) {
  const text = copy.plan;
  const priceText = plan.contractPriced
    ? text.contract
    : plan.priceAmount == null
      ? null
      : plan.priceAmount === 0
        ? text.free
        : formatCopy(text.price, {
            price: formatCopy(copy.compare.money, {
              amount: formatters
                ? formatters.number(plan.priceAmount)
                : String(plan.priceAmount),
            }),
          });
  return (
    <div
      role="group"
      aria-label={text.title}
      className={cn(BOX, "max-w-[560px]")}
    >
      <h3 className={BOX_TITLE}>{text.current}</h3>
      <p className="m-0 text-compact leading-[1.45] font-semibold text-foreground">
        {plan.currentName || plan.currentCode}
      </p>
      {priceText ? <p className={BOX_TEXT}>{priceText}</p> : null}
      <p className={BOX_TEXT}>{text.lede}</p>
      {compare ? (
        <NavAnchor link={compare} className={cn(LNKB, "self-start")}>
          {text.compare}
        </NavAnchor>
      ) : null}
      {invoices ? (
        <NavAnchor link={invoices} className={cn(LNKB, "self-start")}>
          {text.invoices}
        </NavAnchor>
      ) : null}
      {portal && (plan.contractPriced || (plan.priceAmount ?? 0) > 0) ? (
        <div className="flex flex-col items-start">
          <button
            type="button"
            disabled={
              portal.state === "pending" || portal.state === "redirecting"
            }
            onClick={portal.onOpen}
            className={BILLING_BTN}
          >
            {portal.state === "pending"
              ? text.managing
              : portal.state === "redirecting"
                ? text.redirecting
                : text.manage}
          </button>
          <OperationNote
            state={portal.state}
            words={{
              failed: text.manageFailed,
              unknown: text.manageUnknown,
              noCustomer: text.manageNone,
              alreadySubscribed: text.manageFailed,
            }}
          />
        </div>
      ) : null}
    </div>
  );
}

function Usage({
  copy,
  state,
  formatters,
  onRetry,
}: {
  copy: FeatureAvailabilityCopy["billing"];
  state: BillingUsageState;
  formatters?: BillingFormatters;
  onRetry?: () => void;
}) {
  const text = copy.runs;
  const number = (value: number) =>
    formatters ? formatters.number(value) : String(value);
  return (
    <div
      role="group"
      aria-label={text.title}
      className={cn(BOX, "max-w-[560px]")}
    >
      <h3 className={BOX_TITLE}>{text.title}</h3>
      {state.status === "loading" ? (
        <p role="status" className={BOX_TEXT}>
          {text.loading}
        </p>
      ) : state.status === "error" ? (
        <div role="alert" className="flex flex-col items-start gap-2">
          <p className={BOX_TEXT}>{text.error}</p>
          <button type="button" onClick={onRetry} className={BILLING_BTN}>
            {copy.retry}
          </button>
        </div>
      ) : (
        <>
          <p className="m-0 text-compact leading-[1.45] font-semibold text-foreground">
            {formatCopy(text.total, {
              count: number(state.data.runs),
              month: formatters
                ? formatters.date(state.data.periodStart, {
                    month: "long",
                    year: "numeric",
                    timeZone: "UTC",
                  })
                : state.data.periodStart.slice(0, 7),
            })}
          </p>
          <p className={BOX_TEXT}>{text.note}</p>
          {state.data.workspaces.length ? (
            <ul
              aria-label={text.split}
              className="m-0 flex list-none flex-col gap-1 p-0"
            >
              {state.data.workspaces.map((part, index) => (
                <li key={index} className="flex gap-3 text-crumb">
                  <span className="min-w-0 break-words text-foreground">
                    {part.name ??
                      formatCopy(text.others, {
                        count: number(part.workspaceCount),
                      })}
                  </span>
                  <span className="grow" />
                  <span className="text-right text-meta-foreground">
                    {formatCopy(text.line, {
                      runs: number(part.used),
                      members: number(part.memberCount),
                      storage: number(
                        Math.round((part.storageBytes / 1024 ** 3) * 10) / 10,
                      ),
                    })}
                  </span>
                </li>
              ))}
            </ul>
          ) : null}
        </>
      )}
    </div>
  );
}

/**
 * What the workspace's billing grants, with each capability's limit and use.
 * Buying seats is said to be not available yet instead of being drawn from
 * invented data.
 */
export function BillingCapabilitiesSurface({
  copy,
  state,
  onRetry,
  askNames,
  plan,
  notice,
  subscription,
  compare,
  invoices,
  formatters,
  portal,
  usage,
  onRetryUsage,
}: BillingCapabilitiesSurfaceProps) {
  const text = copy.billing;
  let body: React.ReactNode;
  if (state.status === "loading") {
    body = (
      <p role="status" className="m-0 text-compact text-meta-foreground">
        {text.loading}
      </p>
    );
  } else if (state.status === "error") {
    body = (
      <div role="alert" className={cn(BOX, "max-w-[520px]")}>
        <p className={BOX_TEXT}>{text.error}</p>
        <button
          type="button"
          onClick={onRetry}
          className={cn(BILLING_BTN, "self-start")}
        >
          {text.retry}
        </button>
      </div>
    );
  } else if (state.status === "forbidden") {
    body = (
      <div role="status" className={cn(BOX, "max-w-[520px]")}>
        <h3 className={BOX_TITLE}>{text.forbiddenTitle}</h3>
        <p className={BOX_TEXT}>{text.forbiddenBody}</p>
        {askNames?.length ? (
          <p className={BOX_TEXT}>
            {formatCopy(text.forbiddenAsk, { names: askNames.join(", ") })}
          </p>
        ) : null}
      </div>
    );
  } else {
    body = (
      <ul
        aria-label={text.listLabel}
        className="m-0 flex max-w-[560px] list-none flex-col gap-2.5 p-0"
      >
        {state.data.map((item) => (
          <Row key={item.code} copy={text} item={item} />
        ))}
      </ul>
    );
  }
  return (
    <section
      aria-labelledby="billing-capabilities"
      className="flex flex-col gap-4"
    >
      <PageHead id="billing-capabilities" title={text.title} lede={text.lede} />
      {state.status === "ready" ? notice : null}
      {state.status === "ready" && plan ? (
        <PlanCard
          copy={text}
          plan={plan}
          compare={compare}
          invoices={invoices}
          formatters={formatters}
          portal={portal}
        />
      ) : null}
      {state.status === "ready" ? subscription : null}
      {body}
      {state.status === "ready" && usage ? (
        <Usage
          copy={text}
          state={usage}
          formatters={formatters}
          onRetry={onRetryUsage}
        />
      ) : null}
      {state.status === "ready" ? (
        <InfoNote className="max-w-[560px]">
          <b className="font-semibold text-foreground">
            {text.unavailableTitle}.
          </b>{" "}
          {text.unavailableBody}
        </InfoNote>
      ) : null}
    </section>
  );
}
