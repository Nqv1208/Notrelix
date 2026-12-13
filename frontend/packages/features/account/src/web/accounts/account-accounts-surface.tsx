import * as React from "react";
import { Plus } from "lucide-react";
import { Skeleton, cn } from "@notrelix/ui-web";
import {
  canSeePlanLabel,
  type AccountPlanLabel,
  type CreateAccountFailure,
  type CreateAccountInput,
  type MyAccount,
} from "../../core/my-accounts";
import {
  BTN,
  BTN_SM,
  FOCUS,
  LoadError,
  Note,
  PageHead,
  Tag,
  Toast,
  initialsOf,
} from "../shared/account-parts";
import type { AccountSection } from "../shared/account-surface-model";
import { AccountCreateDialog } from "./account-create-dialog";
import type { AccountAccountsCopy } from "./account-accounts.copy";

/** The "Create team account" dialog: open or not, and how the last attempt ended. */
export interface AccountCreateState {
  readonly open: boolean;
  readonly pending: boolean;
  readonly failure: CreateAccountFailure | null;
  readonly onOpenChange: (open: boolean) => void;
  readonly onSubmit: (input: CreateAccountInput) => void;
}

export interface AccountAccountsSurfaceProps {
  readonly copy: AccountAccountsCopy;
  readonly accounts: AccountSection<readonly MyAccount[]>;
  /** More rows are on the server: the page offers "Load more". */
  readonly hasMore: boolean;
  readonly loadingMore: boolean;
  readonly onLoadMore: () => void;
  readonly onRetry: () => void;
  readonly create: AccountCreateState;
  /** The text of the toast at the foot of the page; `null` = none. */
  readonly notice: string | null;
  /**
   * The plan of each Account the person owns or administers, by Account id. The column exists only when the
   * person may see a plan in some Account; an Account without an answer shows an empty cell.
   */
  readonly planLabels?: Readonly<Record<string, AccountPlanLabel>>;
  /** Opens (switches to) an Account. Omitted where the host offers no switch: the rows then have no action. */
  readonly onOpen?: ((account: MyAccount) => void) | null;
  /** The Account in use: its row cannot be opened again. */
  readonly activeAccountId?: string;
  /** The Account being checked for a switch, if any. */
  readonly openingId?: string | null;
  /** Why the last open was refused; the previous Account stays in use. */
  readonly refusal?: {
    readonly name: string;
    readonly reason: "lost" | "unavailable";
  } | null;
}

const MARKS = [
  "bg-mark-blue text-mark-blue-foreground",
  "bg-mark-sage text-mark-sage-foreground",
  "bg-mark-gold text-mark-gold-foreground",
  "bg-mark-coral text-mark-coral-foreground",
  "bg-mark-crimson text-mark-crimson-foreground",
] as const;

/** The tile colour follows the Account id, so an Account keeps its colour wherever it is listed. */
function markOf(id: string): string {
  let sum = 0;
  for (const char of id) sum = (sum + char.charCodeAt(0)) % MARKS.length;
  return MARKS[sum] ?? MARKS[0];
}

const COLUMNS =
  "grid-cols-[minmax(0,1.6fr)_150px_150px] max-md:flex max-md:flex-wrap";
/** The plan column joins the row from the desktop width, as on the board (it is hidden on tablet and phone). */
const COLUMNS_WITH_PLAN =
  "grid-cols-[minmax(0,1.6fr)_150px_150px] lg:grid-cols-[minmax(0,1.6fr)_150px_150px_150px] max-md:flex max-md:flex-wrap";

/**
 * Your accounts (Acc-List): every Account the person is an active member of, with the role they hold there. An
 * Account that is suspended or closed is listed with its state so it reads as unavailable.
 */
export function AccountAccountsSurface({
  copy,
  accounts,
  hasMore,
  loadingMore,
  onLoadMore,
  onRetry,
  create,
  notice,
  planLabels = {},
  onOpen = null,
  activeAccountId,
  openingId = null,
  refusal = null,
}: AccountAccountsSurfaceProps) {
  const titleId = React.useId();
  const showPlan =
    accounts.status === "ready" &&
    accounts.data.some((account) => canSeePlanLabel(account.myRole));
  const columns = showPlan ? COLUMNS_WITH_PLAN : COLUMNS;
  return (
    <section aria-labelledby={titleId} className="flex min-w-0 flex-col gap-4">
      <PageHead
        id={titleId}
        title={copy.title}
        description={copy.description}
        action={
          <button
            type="button"
            onClick={() => create.onOpenChange(true)}
            className={cn(BTN, FOCUS)}
          >
            <Plus aria-hidden="true" className="size-4" strokeWidth={1.8} />
            {copy.create.open}
          </button>
        }
      />
      {refusal ? (
        <div role="alert">
          <Note>
            {(refusal.reason === "lost"
              ? copy.openLost
              : copy.openUnavailable
            ).replace("{{name}}", refusal.name)}
          </Note>
        </div>
      ) : null}
      {accounts.status === "loading" ? (
        <div
          role="status"
          aria-label={copy.loading}
          className="flex flex-col gap-2"
        >
          <Skeleton className="h-9 w-full rounded-[12px]" />
          <Skeleton className="h-[60px] w-full rounded-[12px]" />
          <Skeleton className="h-[60px] w-full rounded-[12px]" />
        </div>
      ) : accounts.status === "error" ? (
        <LoadError
          message={copy.loadError}
          retry={copy.retry}
          onRetry={onRetry}
        />
      ) : accounts.data.length === 0 ? (
        <p className="m-0 text-compact text-meta-foreground">{copy.empty}</p>
      ) : (
        <>
          <ul
            data-f="acc-list"
            aria-labelledby={titleId}
            className="m-0 list-none overflow-hidden rounded-[12px] border border-line bg-popover p-0 dark:bg-card"
          >
            <li
              aria-hidden="true"
              className={cn(
                "grid h-9 items-center gap-3.5 rounded-t-[12px] border-b border-line bg-background px-4 text-micro font-semibold text-meta-foreground max-md:hidden",
                columns,
              )}
            >
              <span>{copy.columnAccount}</span>
              <span>{copy.columnRole}</span>
              {showPlan ? (
                <span className="max-lg:hidden">{copy.columnPlan}</span>
              ) : null}
              <span />
            </li>
            {accounts.data.map((account) => (
              <li
                key={account.id}
                data-f="acc-row"
                className={cn(
                  "grid min-h-[60px] items-center gap-x-3.5 border-t border-line px-4 py-2 first:border-t-0 hover:bg-background max-md:px-3.5 max-md:py-3",
                  columns,
                )}
              >
                <div className="flex min-w-0 items-center gap-[11px] max-md:basis-full">
                  <span
                    aria-hidden="true"
                    className={cn(
                      "grid size-10 shrink-0 place-items-center rounded-[11px] text-compact font-bold",
                      markOf(account.id),
                    )}
                  >
                    {initialsOf(account.name)}
                  </span>
                  <div className="min-w-0">
                    <b className="flex items-center gap-2 truncate text-item-heading leading-[1.45] font-semibold text-foreground">
                      <span className="truncate">{account.name}</span>
                      {account.status === "Active" ? null : (
                        <Tag>{copy.statusLabels[account.status]}</Tag>
                      )}
                    </b>
                    <small className="block truncate text-crumb leading-[1.45] text-meta-foreground">
                      {account.slug}
                    </small>
                  </div>
                </div>
                <span className="min-w-0 truncate text-compact text-foreground max-md:hidden">
                  {copy.roles[account.myRole]}
                </span>
                {showPlan ? (
                  <span className="min-w-0 max-lg:hidden">
                    {planLabels[account.id] ? (
                      <Tag
                        tone={
                          planLabels[account.id]?.tier === "Enterprise"
                            ? "accent"
                            : "neutral"
                        }
                      >
                        {planLabels[account.id]?.name}
                      </Tag>
                    ) : null}
                  </span>
                ) : null}
                {onOpen ? (
                  <div className="flex justify-end max-md:basis-full">
                    <button
                      type="button"
                      disabled={
                        account.id === activeAccountId || openingId !== null
                      }
                      aria-label={`${account.id === activeAccountId ? copy.openActive : copy.open}: ${account.name}`}
                      onClick={() => onOpen(account)}
                      className={cn(BTN_SM, FOCUS)}
                    >
                      {account.id === activeAccountId
                        ? copy.openActive
                        : copy.open}
                    </button>
                  </div>
                ) : null}
              </li>
            ))}
          </ul>
          {hasMore ? (
            <button
              type="button"
              disabled={loadingMore}
              onClick={onLoadMore}
              className={cn(BTN_SM, FOCUS, "self-start")}
            >
              {copy.loadMore}
            </button>
          ) : null}
        </>
      )}
      <AccountCreateDialog copy={copy.create} {...create} />
      {notice ? <Toast>{notice}</Toast> : null}
    </section>
  );
}
