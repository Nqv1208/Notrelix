import * as React from "react";
import { cn } from "@notrelix/ui-web";

import { BTN_PRIMARY, FOCUS, INPUT } from "../shared/account-parts";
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

/** General: the Account's name. An Owner or Admin saves it; everyone else reads. */
export function AccountGeneralSurface(props: AdministrationProps) {
  const { copy, service } = props;
  const t = copy.administration.general;
  const c = copy.administration.common;
  const info = useAdminInfo(service);
  const refresh = useRefreshAdmin();
  const write = useWrite();
  const [draft, setDraft] = React.useState<string | null>(null);
  const [tried, setTried] = React.useState(false);
  const id = React.useId();
  const account = info.data;
  const value = draft ?? account?.name ?? "";
  const trimmed = value.trim();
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

  const save = async (event: React.FormEvent) => {
    event.preventDefault();
    setTried(true);
    if (!account || trimmed === "" || trimmed.length > NAME_MAX) return;
    const failure = await write.run(
      "save",
      () => service.renameAccount(trimmed, account.version),
      t.saved,
    );
    if (failure === null) {
      setDraft(null);
      setTried(false);
    }
    await refresh("info");
  };
  const reload = () => {
    write.clear();
    setDraft(null);
    void refresh("info");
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
            <div>
              <button
                type="submit"
                disabled={write.pending !== null}
                className={cn(BTN_PRIMARY, FOCUS)}
              >
                {write.pending ? t.saving : t.save}
              </button>
            </div>
          )}
        </form>
      )}
    </AdminShell>
  );
}
