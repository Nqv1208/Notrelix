import { ArrowRight, Info, RotateCw, TriangleAlert } from "lucide-react";
import { cn, Skeleton } from "@notrelix/ui-web";

import type { RoleUsage } from "../../core/roles";
import type { AccountAdminOverview } from "../../core/types/account";
import {
  Avatar,
  BTN,
  BTN_SM,
  FOCUS,
  initialsOf,
} from "../shared/account-parts";
import { fillCopy, pluralCopy } from "../shared/account-surface-model";
import type { AccountAdminCopy } from "./account-admin.copy";

export interface RoleUsagePanelProps {
  readonly copy: AccountAdminCopy;
  readonly overview: AccountAdminOverview | null;
  readonly usage: RoleUsage | null;
  readonly isError: boolean;
  readonly onRetry: () => void;
  readonly membersHref: (workspaceId: string) => string;
  readonly onNavigate: (href: string) => void;
}

const ROW =
  "grid grid-cols-[minmax(0,1.4fr)_minmax(0,0.9fr)_minmax(0,1.3fr)_132px] items-center gap-3 px-3.5 py-2.5 max-md:grid-cols-[minmax(0,1fr)_auto_132px] max-md:[&>:nth-child(3)]:hidden";
const SHOWN_FACES = 3;

export function RoleUsagePanel({
  copy,
  overview,
  usage,
  isError,
  onRetry,
  membersHref,
  onNavigate,
}: RoleUsagePanelProps) {
  const u = copy.editor.usage;
  const held = new Map(
    (usage?.workspaces ?? []).map((w) => [w.workspaceId, w.holders]),
  );
  // Every workspace of the Account is listed, busiest first, so an unused one still says so.
  const rows = (overview?.workspaces ?? [])
    .map((workspace) => ({
      workspace,
      holders: held.get(workspace.id) ?? [],
    }))
    .sort((a, b) => b.holders.length - a.holders.length);
  const people = (count: number) =>
    pluralCopy({ one: u.people_one, other: u.people_other }, count);

  return (
    <div className="flex flex-col gap-3">
      <p className="m-0 flex max-w-[64ch] items-start gap-2 rounded-[10px] bg-brand-subtle px-3.5 py-2.5 text-compact leading-[1.5] text-foreground [&>svg]:mt-0.5 [&>svg]:size-4 [&>svg]:flex-none [&>svg]:text-link">
        <Info aria-hidden="true" />
        {fillCopy(u.note, { account: overview?.account.name ?? "" })}
      </p>

      {isError ? (
        <div
          role="alert"
          className="flex items-center gap-2.5 rounded-[10px] bg-danger-subtle px-3.5 py-[11px] text-compact leading-[1.5] text-danger-text max-sm:flex-wrap [&>svg]:size-4 [&>svg]:flex-none"
        >
          <TriangleAlert aria-hidden="true" />
          <span className="min-w-0 flex-1">{u.error}</span>
          <button
            type="button"
            onClick={onRetry}
            className={cn(BTN, FOCUS, "[&_svg]:size-[15px]")}
          >
            <RotateCw aria-hidden="true" />
            {u.retry}
          </button>
        </div>
      ) : null}

      <div className="overflow-hidden rounded-[12px] border border-line bg-surface">
        <div
          className={cn(
            ROW,
            "border-b border-line py-2 text-crumb font-semibold text-meta-foreground",
          )}
        >
          <span>{u.workspace}</span>
          <span>{u.here}</span>
          <span>{u.who}</span>
          <span />
        </div>
        {!usage && !isError ? (
          <div aria-busy="true">
            <span role="status" className="sr-only">
              {u.loading}
            </span>
            {[0, 1, 2].map((i) => (
              <div key={i} className={cn(ROW, i > 0 && "border-t border-line")}>
                <Skeleton className="h-3 w-[60%]" />
                <Skeleton className="h-3 w-[50%]" />
                <Skeleton className="h-3 w-[70%]" />
                <Skeleton className="h-7 w-[110px]" />
              </div>
            ))}
          </div>
        ) : (
          <ul className="m-0 list-none p-0">
            {rows.map(({ workspace, holders }, index) => {
              const href = membersHref(workspace.id);
              const names = holders.map((h) => h.name ?? u.unnamed);
              return (
                <li
                  key={workspace.id}
                  className={cn(ROW, index > 0 && "border-t border-line")}
                >
                  <span className="flex min-w-0 items-center gap-2.5">
                    <span
                      aria-hidden="true"
                      className="grid size-8 flex-none place-items-center rounded-[8px] bg-primary text-crumb font-bold text-primary-foreground"
                    >
                      {initialsOf(workspace.name)}
                    </span>
                    <span className="min-w-0">
                      <b className="block truncate text-compact font-semibold">
                        {workspace.name}
                      </b>
                      {workspace.memberCount !== null ? (
                        <small className="block text-crumb text-meta-foreground">
                          {people(workspace.memberCount)}
                        </small>
                      ) : null}
                    </span>
                  </span>
                  <span className="flex items-center gap-2 text-compact">
                    {holders.length > 0 ? (
                      <>
                        <span className="flex -space-x-1.5">
                          {names.slice(0, SHOWN_FACES).map((name, i) => (
                            <Avatar
                              key={holders[i]?.userId ?? i}
                              name={name}
                              className="size-6 text-frame-cap ring-2 ring-surface"
                            />
                          ))}
                        </span>
                        {people(holders.length)}
                      </>
                    ) : (
                      <span className="text-meta-foreground">{u.nobody}</span>
                    )}
                  </span>
                  <span className="truncate text-crumb text-meta-foreground">
                    {holders.length > 0 ? names.join(", ") : u.notHere}
                  </span>
                  <a
                    href={href}
                    aria-label={fillCopy(u.openLabel, {
                      workspace: workspace.name,
                    })}
                    onClick={(event) => {
                      if (
                        event.button !== 0 ||
                        event.metaKey ||
                        event.ctrlKey ||
                        event.shiftKey ||
                        event.altKey
                      )
                        return;
                      event.preventDefault();
                      onNavigate(href);
                    }}
                    className={cn(BTN_SM, FOCUS, "gap-1 [&_svg]:size-3.5")}
                  >
                    {u.open}
                    <ArrowRight aria-hidden="true" />
                  </a>
                </li>
              );
            })}
          </ul>
        )}
      </div>
    </div>
  );
}
