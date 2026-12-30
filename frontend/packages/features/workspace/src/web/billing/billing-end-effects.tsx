import { cn } from "@notrelix/ui-web";
import { formatCopy } from "../shell/shell-models";
import type { SectionState } from "../home/home-models";
import type { BillingCopy } from "./billing.copy";
import { BILLING_BTN_SM, BOX_TEXT } from "./billing-parts";
import type { BillingFormatters } from "./billing-models";

/** One capability that will not fit the plan the account falls back to. `limit` is null when that plan does not have it. */
export interface BillingEndEffectDto {
  readonly code: string;
  readonly limit: number | null;
  readonly used: number;
  /** Which things are over, when the limit counts things with names. */
  readonly items?: {
    readonly names: readonly string[];
    readonly more: number;
    readonly hidden: number;
  };
}

/** What the end of the paid plan would mean, as the backend works it out. */
export interface BillingEndPreviewDto {
  readonly planName: string;
  readonly effects: readonly BillingEndEffectDto[];
}

/**
 * What will not fit when the paid plan ends, shown before the person cancels it. The account keeps everything, so the words say
 * what can no longer be added. A read that failed says so and never reads as "nothing is over".
 */
export function BillingEndEffects({
  copy,
  formatters,
  state,
  onRetry,
}: {
  copy: BillingCopy["subscription"]["end"]["effects"];
  formatters: BillingFormatters;
  state: SectionState<BillingEndPreviewDto>;
  onRetry: () => void;
}) {
  if (state.status === "error") {
    return (
      <div role="alert" className="mt-2 flex flex-wrap items-center gap-2">
        <p className={BOX_TEXT}>{copy.error}</p>
        <button type="button" onClick={onRetry} className={BILLING_BTN_SM}>
          {copy.retry}
        </button>
      </div>
    );
  }
  const plan = state.status === "ready" ? state.data.planName : "";
  const effects = state.status === "ready" ? state.data.effects : [];
  const words = ({ code, limit, used }: BillingEndEffectDto) =>
    limit === null
      ? formatCopy(copy.lost[code] ?? copy.lostOther, { code, plan })
      : formatCopy(copy.over[code] ?? copy.overOther, {
          code,
          plan,
          used: formatters.number(used),
          limit: formatters.number(limit),
        });
  return (
    <div role="status" className="mt-2">
      {state.status === "loading" ? (
        <p className={BOX_TEXT}>{copy.loading}</p>
      ) : effects.length === 0 ? (
        <p className={BOX_TEXT}>{formatCopy(copy.none, { plan })}</p>
      ) : (
        <>
          <p className={cn(BOX_TEXT, "font-semibold text-foreground")}>
            {formatCopy(copy.title, { plan })}
          </p>
          <ul className="m-0 mt-1 flex list-disc flex-col gap-1 pl-4">
            {effects.map((effect) => (
              <li key={effect.code} className={cn(BOX_TEXT, "text-foreground")}>
                {words(effect)}
                {effect.items && (
                  <OverItems copy={copy} formatters={formatters} {...effect} />
                )}
              </li>
            ))}
          </ul>
          {effects.some((effect) => effect.items) && (
            <p className={cn(BOX_TEXT, "mt-1")}>{copy.order}</p>
          )}
          <p className={cn(BOX_TEXT, "mt-1")}>{copy.stays}</p>
        </>
      )}
    </div>
  );
}

/** The names the person may see, then how many more there are and how many are not named to them. */
function OverItems({
  copy,
  formatters,
  code,
  items,
}: {
  copy: BillingCopy["subscription"]["end"]["effects"];
  formatters: BillingFormatters;
  code: string;
  items?: BillingEndEffectDto["items"];
}) {
  if (!items) return null;
  const { names, more, hidden } = items;
  return (
    <ul className="m-0 mt-0.5 flex list-[circle] flex-col pl-4 text-muted-foreground">
      {names.map((name, index) => (
        <li key={`${index}:${name}`} className="break-words">
          {name}
        </li>
      ))}
      {more > 0 && (
        <li>{formatCopy(copy.more, { count: formatters.number(more) })}</li>
      )}
      {hidden > 0 && (
        <li>
          {formatCopy(copy.hidden[code] ?? copy.hiddenOther, {
            count: formatters.number(hidden),
          })}
        </li>
      )}
    </ul>
  );
}
