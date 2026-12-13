import * as React from "react";
import { useQueryClient } from "@tanstack/react-query";
import { cn } from "@notrelix/ui-web";

import type { AccountMember } from "../../core/administration";
import type { AccountService } from "../../core/api/account.service";
import type { StepUpRequirement } from "../../core/types/account";
import { FOCUS, INPUT } from "../shared/account-parts";
import { fillCopy } from "../shared/account-surface-model";
import {
  ConfirmPanel,
  FIELD_LABEL,
  Notice,
  type useWrite,
} from "./account-administration-kit";
import type { AccountAdminCopy } from "./account-admin.copy";

const PURPOSE = "ManageAccountLifecycle" as const;

export interface TransferOwnershipPanelProps {
  readonly copy: AccountAdminCopy;
  readonly service: AccountService;
  readonly member: AccountMember;
  readonly write: ReturnType<typeof useWrite>;
  readonly onCancel: () => void;
  readonly onDone: () => void;
}

/** "Make owner": the Owner confirms with a fresh proof, and chooses to keep Owner or step down to Admin. */
export function TransferOwnershipPanel(props: TransferOwnershipPanelProps) {
  const { copy, service, member, write } = props;
  const t = copy.administration.members;
  const d = copy.administration.danger;
  const c = copy.administration.common;
  const client = useQueryClient();
  const ids = React.useId();
  const [requirement, setRequirement] =
    React.useState<StepUpRequirement | null>(null);
  const [requirementFailed, setRequirementFailed] = React.useState(false);
  const [proof, setProof] = React.useState("");
  const [keep, setKeep] = React.useState(false);

  const begin = React.useCallback(async () => {
    setRequirementFailed(false);
    setRequirement(null);
    try {
      setRequirement(await service.getStepUpRequirement(PURPOSE));
    } catch {
      setRequirementFailed(true);
    }
  }, [service]);
  React.useEffect(() => {
    void begin();
  }, [begin]);

  const ready =
    requirement !== null &&
    requirement.factor !== "oauth" &&
    proof.trim() !== "";
  const submit = async () => {
    if (!requirement) return;
    const failure = await write.run(
      member.id,
      async () => {
        const stepUpToken =
          requirement.factor === "mfa"
            ? await service.completeStepUpWithCode(
                PURPOSE,
                requirement.challengeToken ?? "",
                proof.trim(),
              )
            : await service.completeStepUpWithPassword(PURPOSE, proof);
        await service.transferOwnership(member.id, {
          keepOwnerRole: keep,
          expectedVersion: member.version,
          stepUpToken,
        });
      },
      fillCopy(keep ? t.transferDoneKept : t.transferDone, {
        name: member.name,
      }),
    );
    if (failure === null) {
      props.onDone();
      // Every permission of the signed-in person may have changed with the role.
      await client.invalidateQueries();
    } else setProof("");
  };

  return (
    <ConfirmPanel
      title={fillCopy(t.transferTitle, { name: member.name })}
      body={t.transferBody}
      confirm={t.transferConfirm}
      cancel={t.keep}
      busyLabel={c.loading}
      busy={write.pending === member.id}
      danger={false}
      disabled={!ready}
      onConfirm={() => void submit()}
      onCancel={props.onCancel}
    >
      <label className="flex items-center gap-2 text-compact">
        <input
          type="checkbox"
          checked={keep}
          onChange={(event) => setKeep(event.target.checked)}
          className={FOCUS}
        />
        {t.transferKeep}
      </label>
      <span className="text-crumb text-meta-foreground">
        {keep
          ? fillCopy(t.transferKeepNote, { name: member.name })
          : t.transferStepDownNote}
      </span>
      <div className="flex flex-col gap-1.5">
        <b className="text-compact font-semibold">{d.verifyHeading}</b>
        {requirementFailed ? (
          <Notice
            title={d.noStepUp}
            action={{ label: c.retry, onClick: () => void begin() }}
          />
        ) : !requirement ? (
          <span role="status" className="text-crumb text-meta-foreground">
            {c.loading}
          </span>
        ) : requirement.factor === "oauth" ? (
          <Notice tone="warning" title={d.verifyProvider} />
        ) : (
          <>
            <label htmlFor={`${ids}-proof`} className={FIELD_LABEL}>
              {requirement.factor === "mfa" ? d.verifyCode : d.verifyPassword}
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
            {d.verifyInvalid}
          </span>
        ) : write.failure === "step-up-required" ? (
          <span role="alert" className="text-xs text-danger-text">
            {d.verifyRequired}
          </span>
        ) : write.failure === "invalid" ? (
          <span role="alert" className="text-xs text-danger-text">
            {fillCopy(t.transferInvalid, { name: member.name })}
          </span>
        ) : null}
      </div>
    </ConfirmPanel>
  );
}
