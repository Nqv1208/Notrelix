import * as React from "react";
import { useAccountId } from "@notrelix/query";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { cn } from "@notrelix/ui-web";

import type { AccountService } from "../../core/api/account.service";
import {
  adminFailureOf,
  type AccountInfo,
  type AdminFailure,
} from "../../core/administration";
import { accountQueryKeys } from "../../query/keys";
import { BTN, BTN_DANGER, BTN_PRIMARY, FOCUS } from "../shared/account-parts";
import type { AccountAdminCopy } from "./account-admin.copy";
import {
  AccountAdminFrame,
  type AccountAdminLinks,
  type AccountAdminSection,
  PANEL,
  Skeleton,
} from "./account-admin-frame";

/** What every administration surface is given: its copy, the service and where the nav goes. */
export interface AdministrationProps {
  readonly copy: AccountAdminCopy;
  readonly service: AccountService;
  readonly links: AccountAdminLinks;
  readonly onNavigate: (href: string) => void;
}

/** The Account with its status and version; every write of a surface quotes the version read here or in its own list. */
export function useAdminInfo(service: AccountService) {
  const accountId = useAccountId();
  return useQuery({
    queryKey: accountQueryKeys.info(accountId),
    queryFn: () => service.getAccountInfo(),
    retry: false,
  });
}

/** Reads again everything the administration shows: after a write or a 412. */
export function useRefreshAdmin() {
  const accountId = useAccountId();
  const client = useQueryClient();
  return React.useCallback(
    (
      ...keys: ReadonlyArray<
        "info" | "members" | "invitations" | "lifecycle" | "region" | "routes"
      >
    ) =>
      Promise.all(
        keys.map((key) =>
          client.invalidateQueries({
            queryKey: accountQueryKeys[key](accountId),
          }),
        ),
      ),
    [accountId, client],
  );
}

const BANNER =
  "flex items-start gap-2.5 rounded-[10px] px-3.5 py-[11px] text-compact leading-[1.5]";

/** A refusal or a failed load, with what to do next. */
export function Notice({
  title,
  body,
  action,
  tone = "danger",
  role = "alert",
}: {
  title: string;
  body?: string;
  action?: { label: string; onClick: () => void };
  tone?: "danger" | "warning" | "ok";
  role?: "alert" | "status";
}) {
  return (
    <div
      role={role}
      className={cn(
        BANNER,
        "max-sm:flex-wrap",
        tone === "danger" && "bg-danger-subtle text-danger-text",
        tone === "warning" &&
          "bg-warning-subtle text-warning-subtle-foreground",
        tone === "ok" && "bg-success-subtle text-success-subtle-foreground",
      )}
    >
      <span className="min-w-0 flex-1">
        <b className="font-semibold text-foreground">{title}</b>
        {body ? (
          <>
            <br />
            {body}
          </>
        ) : null}
      </span>
      {action ? (
        <button
          type="button"
          onClick={action.onClick}
          className={cn(BTN, FOCUS)}
        >
          {action.label}
        </button>
      ) : null}
    </div>
  );
}

export function LoadingRows({ label }: { label: string }) {
  return (
    <div
      role="status"
      aria-busy="true"
      aria-label={label}
      className={cn(
        "flex flex-col gap-3 rounded-[12px] border border-line p-4",
        PANEL,
      )}
    >
      <Skeleton className="h-4 w-[40%]" />
      <Skeleton className="h-9 w-full" />
      <Skeleton className="h-9 w-[70%]" />
    </div>
  );
}

/** The Closed or Suspended account reads, never writes: said once, on every section. */
export function StatusBanner({
  copy,
  info,
}: {
  copy: AccountAdminCopy;
  info: AccountInfo | undefined;
}) {
  const c = copy.administration.common;
  if (!info || info.status === "Active") return null;
  const closed = info.status === "Closed";
  return (
    <Notice
      tone="warning"
      role="status"
      title={closed ? c.closedTitle : c.suspendedTitle}
      body={closed ? c.closedBody : c.suspendedBody}
    />
  );
}

/** The frame of one administration section: the nav, the status banner, then the section. */
export function AdminShell({
  copy,
  links,
  onNavigate,
  section,
  info,
  heading,
  children,
}: AdministrationProps & {
  section: AccountAdminSection;
  info: AccountInfo | undefined;
  heading: string;
  children: React.ReactNode;
}) {
  return (
    <AccountAdminFrame
      copy={copy}
      section={section}
      overview={null}
      accountName={info?.name ?? null}
      myRole={info?.myRole ?? null}
      links={links}
      onNavigate={onNavigate}
    >
      <h2 className="m-0 text-lg leading-[1.45] font-[650]">{heading}</h2>
      <StatusBanner copy={copy} info={info} />
      {children}
    </AccountAdminFrame>
  );
}

/** What a refused write says; a 412 is told apart because it offers the reload. */
export function failureText(
  copy: AccountAdminCopy,
  failure: AdminFailure,
): string {
  const c = copy.administration.common;
  if (failure === "closed") return c.closedBody;
  if (failure === "forbidden") return c.forbiddenBody;
  return c.failed;
}

/** One write at a time: its pending key, its last refusal, and `run` that folds both. */
export function useWrite() {
  const [pending, setPending] = React.useState<string | null>(null);
  const [failure, setFailure] = React.useState<AdminFailure | null>(null);
  const [done, setDone] = React.useState<string | null>(null);
  const run = React.useCallback(
    async (
      key: string,
      call: () => Promise<unknown>,
      message?: string,
    ): Promise<AdminFailure | null> => {
      setPending(key);
      setFailure(null);
      setDone(null);
      try {
        await call();
        setPending(null);
        if (message) setDone(message);
        return null;
      } catch (error) {
        const refusal = adminFailureOf(error);
        setPending(null);
        setFailure(refusal);
        return refusal;
      }
    },
    [],
  );
  const clear = React.useCallback(() => {
    setFailure(null);
    setDone(null);
  }, []);
  return { pending, failure, done, run, clear, setFailure, setDone };
}

/** The shown outcome of a write: a conflict with Reload, or the refusal. */
export function WriteOutcome({
  copy,
  failure,
  done,
  onReload,
  skip,
}: {
  copy: AccountAdminCopy;
  failure: AdminFailure | null;
  done: string | null;
  onReload: () => void;
  /** Failures the surface words itself. */
  skip?: readonly AdminFailure[];
}) {
  const c = copy.administration.common;
  if (failure === "stale")
    return (
      <Notice
        title={c.staleTitle}
        body={c.staleBody}
        action={{ label: c.reload, onClick: onReload }}
      />
    );
  if (failure && !skip?.includes(failure))
    return <Notice title={failureText(copy, failure)} />;
  if (done) return <Notice tone="ok" role="status" title={done} />;
  return null;
}

/** The inline confirmation a destructive or consequential step grows into, in place. */
export function ConfirmPanel({
  title,
  body,
  confirm,
  cancel,
  busyLabel,
  busy,
  danger = true,
  disabled,
  onConfirm,
  onCancel,
  children,
}: {
  title: string;
  body: string;
  confirm: string;
  cancel: string;
  busyLabel: string;
  busy: boolean;
  danger?: boolean;
  disabled?: boolean;
  onConfirm: () => void;
  onCancel: () => void;
  children?: React.ReactNode;
}) {
  const ref = React.useRef<HTMLDivElement>(null);
  React.useEffect(() => ref.current?.focus(), []);
  return (
    <div
      ref={ref}
      tabIndex={-1}
      role="group"
      aria-label={title}
      className={cn(
        "flex flex-col gap-2.5 rounded-[10px] border px-4 py-3",
        danger ? "border-danger-text/40" : "border-line-strong",
        PANEL,
        FOCUS,
      )}
    >
      <b className="text-body font-semibold">{title}</b>
      <p className="m-0 text-compact leading-[1.5] text-muted-foreground">
        {body}
      </p>
      {children}
      <div className="flex gap-2">
        <button
          type="button"
          disabled={busy || disabled}
          onClick={onConfirm}
          className={cn(danger ? BTN_DANGER : BTN_PRIMARY, FOCUS)}
        >
          {busy ? busyLabel : confirm}
        </button>
        <button
          type="button"
          disabled={busy}
          onClick={onCancel}
          className={cn(BTN, FOCUS)}
        >
          {cancel}
        </button>
      </div>
    </div>
  );
}

export const FIELD_LABEL = "text-crumb font-semibold text-foreground";
