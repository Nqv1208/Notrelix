import * as React from "react";
import { useAccountId } from "@notrelix/query";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { cn } from "@notrelix/ui-web";

import type { StepUpRequirement } from "../../core/types/account";
import { accountQueryKeys } from "../../query/keys";
import { BTN_DANGER, BTN_PRIMARY, FOCUS, INPUT } from "../shared/account-parts";
import { fillCopy } from "../shared/account-surface-model";
import { PANEL } from "./account-admin-frame";
import {
  AdminShell,
  ConfirmPanel,
  FIELD_LABEL,
  LoadingRows,
  Notice,
  useAdminInfo,
  useRefreshAdmin,
  useWrite,
  WriteOutcome,
  type AdministrationProps,
} from "./account-administration-kit";

const PURPOSE = "ManageAccountLifecycle" as const;
const DAY = 86_400_000;

export interface AccountDangerSurfaceProps extends AdministrationProps {
  readonly formatDate?: (iso: string) => string;
  readonly now?: () => number;
}

/** Danger zone (Owner only): impact preview, close with the name and a step-up proof, reopen inside the window. */
export function AccountDangerSurface(props: AccountDangerSurfaceProps) {
  const { copy, service } = props;
  const t = copy.administration.danger;
  const c = copy.administration.common;
  const formatDate = props.formatDate ?? ((iso: string) => iso.slice(0, 10));
  const now = props.now ?? Date.now;
  const accountId = useAccountId();
  const client = useQueryClient();
  const info = useAdminInfo(service);
  const account = info.data;
  const isOwner = account?.myRole === "Owner";
  const lifecycle = useQuery({
    queryKey: accountQueryKeys.lifecycle(accountId),
    queryFn: () => service.getLifecycle(),
    enabled: isOwner,
    retry: false,
  });
  const refresh = useRefreshAdmin();
  const write = useWrite();
  const [open, setOpen] = React.useState<"close" | "reopen" | null>(null);
  const [requirement, setRequirement] =
    React.useState<StepUpRequirement | null>(null);
  const [requirementFailed, setRequirementFailed] = React.useState(false);
  const [confirmName, setConfirmName] = React.useState("");
  const [proof, setProof] = React.useState("");
  const [reason, setReason] = React.useState("");
  const [mismatch, setMismatch] = React.useState(false);
  const ids = React.useId();
  const data = lifecycle.data;
  const closed = data?.status === "Closed";

  const begin = async (which: "close" | "reopen") => {
    write.clear();
    setOpen(which);
    setProof("");
    setConfirmName("");
    setMismatch(false);
    setRequirementFailed(false);
    setRequirement(null);
    try {
      setRequirement(await service.getStepUpRequirement(PURPOSE));
    } catch {
      setRequirementFailed(true);
    }
  };
  const stepUp = async (): Promise<string> => {
    if (!requirement) throw new Error("no requirement");
    return requirement.factor === "mfa"
      ? service.completeStepUpWithCode(
          PURPOSE,
          requirement.challengeToken ?? "",
          proof.trim(),
        )
      : service.completeStepUpWithPassword(PURPOSE, proof);
  };
  const submit = async () => {
    if (!data) return;
    if (open === "close" && confirmName.trim() !== data.name) {
      setMismatch(true);
      return;
    }
    setMismatch(false);
    const failure = await write.run(
      open ?? "close",
      async () => {
        const stepUpToken = await stepUp();
        if (open === "close")
          await service.closeAccount({
            confirmName: confirmName.trim(),
            expectedVersion: data.version,
            stepUpToken,
          });
        else
          await service.reopenAccount({
            expectedVersion: data.version,
            stepUpToken,
            reason: reason.trim() || undefined,
          });
      },
      open === "close" ? t.closedDone : t.reopened,
    );
    if (failure === null) {
      setOpen(null);
      // The workspaces read the status too: every cached read is stale now.
      await client.invalidateQueries();
    } else {
      if (failure === "name-mismatch") setMismatch(true);
      setProof("");
      if (failure === "stale") await refresh("lifecycle", "info");
    }
  };

  const ready =
    requirement !== null &&
    requirement.factor !== "oauth" &&
    proof.trim() !== "" &&
    (open !== "close" || confirmName.trim() !== "");
  const verify = (
    <div className="flex flex-col gap-1.5">
      <b className="text-compact font-semibold">{t.verifyHeading}</b>
      {requirementFailed ? (
        <Notice
          title={t.noStepUp}
          action={{
            label: c.retry,
            onClick: () => void begin(open ?? "close"),
          }}
        />
      ) : !requirement ? (
        <span role="status" className="text-crumb text-meta-foreground">
          {c.loading}
        </span>
      ) : requirement.factor === "oauth" ? (
        <Notice tone="warning" title={t.verifyProvider} />
      ) : (
        <>
          <label htmlFor={`${ids}-proof`} className={FIELD_LABEL}>
            {requirement.factor === "mfa" ? t.verifyCode : t.verifyPassword}
          </label>
          <input
            id={`${ids}-proof`}
            type={requirement.factor === "mfa" ? "text" : "password"}
            inputMode={requirement.factor === "mfa" ? "numeric" : undefined}
            autoComplete={
              requirement.factor === "mfa"
                ? "one-time-code"
                : "current-password"
            }
            value={proof}
            onChange={(event) => {
              setProof(event.target.value);
              write.clear();
            }}
            className={cn(INPUT, FOCUS)}
          />
        </>
      )}
      {write.failure === "step-up-invalid" ? (
        <span role="alert" className="text-xs text-danger-text">
          {t.verifyInvalid}
        </span>
      ) : write.failure === "step-up-required" ? (
        <span role="alert" className="text-xs text-danger-text">
          {t.verifyRequired}
        </span>
      ) : null}
    </div>
  );
  const outcome = (
    <WriteOutcome
      copy={copy}
      failure={write.failure}
      done={write.done}
      skip={["step-up-invalid", "step-up-required", "name-mismatch"]}
      onReload={() => {
        write.clear();
        setOpen(null);
        void refresh("lifecycle", "info");
      }}
    />
  );
  const windowEnd =
    data?.closedAt != null
      ? new Date(Date.parse(data.closedAt) + data.reopenWindowDays * DAY)
      : null;
  const windowOver = windowEnd !== null && now() > windowEnd.getTime();

  return (
    <AdminShell {...props} section="danger" info={account} heading={t.title}>
      {info.isError || (isOwner && lifecycle.isError) ? (
        <Notice
          title={c.errorTitle}
          body={c.errorBody}
          action={{
            label: c.retry,
            onClick: () => {
              void info.refetch();
              void lifecycle.refetch();
            },
          }}
        />
      ) : !account ? (
        <LoadingRows label={c.loading} />
      ) : !isOwner ? (
        <Notice title={c.forbiddenTitle} body={c.forbiddenOwnerBody} />
      ) : !data ? (
        <LoadingRows label={c.loading} />
      ) : closed ? (
        <div
          className={cn(
            "flex max-w-[560px] flex-col gap-3 rounded-[12px] border border-line-strong p-4",
            PANEL,
          )}
        >
          <b className="text-body font-semibold">{t.closedBannerTitle}</b>
          {data.closedAt ? (
            <span className="text-compact text-muted-foreground">
              {fillCopy(t.closedSince, { date: formatDate(data.closedAt) })}{" "}
              {windowEnd && !windowOver
                ? fillCopy(t.reopenUntil, {
                    date: formatDate(windowEnd.toISOString()),
                  })
                : null}
            </span>
          ) : null}
          {windowOver ? (
            <Notice tone="warning" role="status" title={t.reopenWindowOver} />
          ) : null}
          {outcome}
          {open === "reopen" ? (
            <ConfirmPanel
              title={fillCopy(t.reopenTitle, { name: data.name })}
              body={t.reopenBody}
              confirm={t.confirmReopen}
              cancel={t.cancel}
              busyLabel={t.reopening}
              busy={write.pending === "reopen"}
              danger={false}
              disabled={!ready}
              onConfirm={() => void submit()}
              onCancel={() => setOpen(null)}
            >
              <div className="flex flex-col gap-1.5">
                <label htmlFor={`${ids}-reason`} className={FIELD_LABEL}>
                  {t.reasonLabel}
                </label>
                <input
                  id={`${ids}-reason`}
                  value={reason}
                  onChange={(event) => setReason(event.target.value)}
                  className={cn(INPUT, FOCUS)}
                />
              </div>
              {verify}
            </ConfirmPanel>
          ) : windowOver ? null : (
            <div>
              <button
                type="button"
                onClick={() => void begin("reopen")}
                className={cn(BTN_PRIMARY, FOCUS)}
              >
                {t.reopen}
              </button>
            </div>
          )}
        </div>
      ) : (
        <div
          className={cn(
            "flex max-w-[560px] flex-col gap-3 rounded-[12px] border border-danger-text/40 p-4",
            PANEL,
          )}
        >
          <b className="text-body font-semibold">{t.closeHeading}</b>
          <span className="text-compact font-semibold">{t.impact}</span>
          <ul className="m-0 flex list-disc flex-col gap-1 pl-5 text-compact text-muted-foreground">
            <li>{fillCopy(t.impactMembers, { count: data.members })}</li>
            <li>{fillCopy(t.impactWorkspaces, { count: data.workspaces })}</li>
            <li>
              {fillCopy(t.impactInvitations, {
                count: data.pendingInvitations,
              })}
            </li>
            <li>{fillCopy(t.impactRoutes, { count: data.routes })}</li>
          </ul>
          <span className="text-compact text-muted-foreground">
            {fillCopy(t.window, { days: data.reopenWindowDays })}
          </span>
          {outcome}
          {open === "close" ? (
            <ConfirmPanel
              title={fillCopy(t.closeTitle, { name: data.name })}
              body={t.closeBody}
              confirm={t.confirmClose}
              cancel={t.cancel}
              busyLabel={t.closing}
              busy={write.pending === "close"}
              disabled={!ready}
              onConfirm={() => void submit()}
              onCancel={() => setOpen(null)}
            >
              <div className="flex flex-col gap-1.5">
                <label htmlFor={`${ids}-name`} className={FIELD_LABEL}>
                  {t.nameLabel}
                </label>
                <input
                  id={`${ids}-name`}
                  value={confirmName}
                  autoComplete="off"
                  aria-invalid={mismatch ? true : undefined}
                  onChange={(event) => {
                    setConfirmName(event.target.value);
                    setMismatch(false);
                  }}
                  className={cn(INPUT, FOCUS)}
                />
                {mismatch ? (
                  <span role="alert" className="text-xs text-danger-text">
                    {t.nameMismatch}
                  </span>
                ) : null}
              </div>
              {verify}
            </ConfirmPanel>
          ) : (
            <div>
              <button
                type="button"
                onClick={() => void begin("close")}
                className={cn(BTN_DANGER, FOCUS)}
              >
                {t.close}
              </button>
            </div>
          )}
        </div>
      )}
    </AdminShell>
  );
}
