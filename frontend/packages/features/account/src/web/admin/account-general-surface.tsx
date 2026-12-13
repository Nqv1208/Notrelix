import * as React from "react";
import { cn } from "@notrelix/ui-web";

import { BTN, BTN_PRIMARY, FOCUS, INPUT } from "../shared/account-parts";
import {
  AdminShell,
  FIELD_LABEL,
  LoadingRows,
  Notice,
  useAdminInfo,
  useRefreshAdmin,
  useWrite,
  WriteOutcome,
  type AdministrationProps,
} from "./account-administration-kit";

const NAME_MAX = 160;
const LEGAL_MAX = 200;

/** General: the Account's name and legal name, and its fixed identifier. An Owner or Admin saves; everyone else reads. */
export function AccountGeneralSurface(props: AdministrationProps) {
  const { copy, service } = props;
  const t = copy.administration.general;
  const c = copy.administration.common;
  const info = useAdminInfo(service);
  const refresh = useRefreshAdmin();
  const write = useWrite();
  const [draft, setDraft] = React.useState<string | null>(null);
  const [legalDraft, setLegalDraft] = React.useState<string | null>(null);
  const [tried, setTried] = React.useState(false);
  const id = React.useId();
  const account = info.data;
  const value = draft ?? account?.name ?? "";
  const trimmed = value.trim();
  const legalValue = legalDraft ?? account?.legalName ?? "";
  const legalTrimmed = legalValue.trim();
  const nameChanged = !!account && trimmed !== account.name;
  const legalChanged = !!account && legalTrimmed !== account.legalName;
  const dirty = draft !== null || legalDraft !== null;
  const readOnly =
    !account ||
    (account.myRole !== "Owner" && account.myRole !== "Admin") ||
    account.status !== "Active";
  const error =
    tried && trimmed === ""
      ? t.nameEmpty
      : trimmed.length > NAME_MAX
        ? t.nameTooLong
        : null;
  const legalError = legalTrimmed.length > LEGAL_MAX ? t.legalTooLong : null;

  const save = async (event: React.FormEvent) => {
    event.preventDefault();
    setTried(true);
    if (
      !account ||
      trimmed === "" ||
      trimmed.length > NAME_MAX ||
      legalTrimmed.length > LEGAL_MAX
    )
      return;
    const failure = await write.run(
      "save",
      async () => {
        // Each write bumps the Account version by one, so the second quotes the version after the first.
        if (nameChanged) await service.renameAccount(trimmed, account.version);
        if (legalChanged)
          await service.setLegalName(
            legalTrimmed,
            account.version + (nameChanged ? 1 : 0),
          );
      },
      t.saved,
    );
    if (failure === null) {
      setDraft(null);
      setLegalDraft(null);
      setTried(false);
    }
    await refresh("info");
  };
  const reload = () => {
    write.clear();
    setDraft(null);
    setLegalDraft(null);
    void refresh("info");
  };
  const discard = () => {
    write.clear();
    setDraft(null);
    setLegalDraft(null);
    setTried(false);
  };

  return (
    <AdminShell {...props} section="general" info={account} heading={t.title}>
      {info.isError ? (
        <Notice
          title={c.errorTitle}
          body={c.errorBody}
          action={{ label: c.retry, onClick: () => void info.refetch() }}
        />
      ) : !account ? (
        <LoadingRows label={t.loadingLabel} />
      ) : (
        <form
          noValidate
          onSubmit={(event) => void save(event)}
          className="flex max-w-[520px] flex-col gap-2"
        >
          <label htmlFor={id} className={FIELD_LABEL}>
            {t.nameLabel}
          </label>
          <input
            id={id}
            value={value}
            readOnly={readOnly}
            disabled={readOnly}
            maxLength={NAME_MAX + 40}
            aria-invalid={error ? true : undefined}
            aria-describedby={`${id}-hint`}
            onChange={(event) => {
              setDraft(event.target.value);
              write.clear();
            }}
            className={cn(INPUT, FOCUS)}
          />
          <span
            id={`${id}-hint`}
            role={error ? "alert" : undefined}
            className={cn(
              "text-xs leading-[1.45]",
              error ? "text-danger-text" : "text-meta-foreground",
            )}
          >
            {error ?? t.nameHint}
          </span>
          <label htmlFor={`${id}-legal`} className={cn(FIELD_LABEL, "mt-2")}>
            {t.legalLabel}
          </label>
          <input
            id={`${id}-legal`}
            value={legalValue}
            readOnly={readOnly}
            disabled={readOnly}
            maxLength={LEGAL_MAX + 40}
            aria-invalid={legalError ? true : undefined}
            aria-describedby={`${id}-legal-hint`}
            onChange={(event) => {
              setLegalDraft(event.target.value);
              write.clear();
            }}
            className={cn(INPUT, FOCUS)}
          />
          <span
            id={`${id}-legal-hint`}
            role={legalError ? "alert" : undefined}
            className={cn(
              "text-xs leading-[1.45]",
              legalError ? "text-danger-text" : "text-meta-foreground",
            )}
          >
            {legalError ?? t.legalHint}
          </span>
          <label htmlFor={`${id}-slug`} className={cn(FIELD_LABEL, "mt-2")}>
            {t.slugLabel}
          </label>
          <input
            id={`${id}-slug`}
            value={account.slug}
            readOnly
            aria-describedby={`${id}-slug-hint`}
            className={cn(INPUT, FOCUS)}
          />
          <span
            id={`${id}-slug-hint`}
            className="text-xs leading-[1.45] text-meta-foreground"
          >
            {t.slugHint}
          </span>
          {account.status === "Active" &&
          account.myRole !== "Owner" &&
          account.myRole !== "Admin" ? (
            <span className="text-crumb text-meta-foreground">
              {t.memberReadOnly}
            </span>
          ) : null}
          <WriteOutcome
            copy={copy}
            failure={write.failure}
            done={write.done}
            onReload={reload}
          />
          {readOnly ? null : (
            <div className="flex gap-2">
              <button
                type="submit"
                disabled={write.pending !== null}
                className={cn(BTN_PRIMARY, FOCUS)}
              >
                {write.pending ? t.saving : t.save}
              </button>
              {dirty ? (
                <button
                  type="button"
                  disabled={write.pending !== null}
                  onClick={discard}
                  className={cn(BTN, FOCUS)}
                >
                  {c.cancel}
                </button>
              ) : null}
            </div>
          )}
        </form>
      )}
    </AdminShell>
  );
}
