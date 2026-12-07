import * as React from "react";
import { useAccountId } from "@notrelix/query";
import { useQuery } from "@tanstack/react-query";
import { cn } from "@notrelix/ui-web";

import { accountQueryKeys } from "../../query/keys";
import { BTN_PRIMARY, FOCUS, INPUT } from "../shared/account-parts";
import { fillCopy } from "../shared/account-surface-model";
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

/** The default region of new data: pick from the supported list, confirm that existing data stays. */
export function AccountRegionSurface(props: AdministrationProps) {
  const { copy, service } = props;
  const t = copy.administration.region;
  const c = copy.administration.common;
  const accountId = useAccountId();
  const info = useAdminInfo(service);
  const account = info.data;
  const allowed = account?.myRole === "Owner" || account?.myRole === "Admin";
  const region = useQuery({
    queryKey: accountQueryKeys.region(accountId),
    queryFn: () => service.getRegion(),
    enabled: allowed,
    retry: false,
  });
  const refresh = useRefreshAdmin();
  const write = useWrite();
  const [choice, setChoice] = React.useState("");
  const [confirming, setConfirming] = React.useState(false);
  const id = React.useId();
  const data = region.data;
  const nameOf = (code: string) =>
    data?.supported.find((r) => r.code === code)?.name ?? code;
  const writable = allowed && account?.status === "Active";
  const unchanged = !choice || choice === data?.defaultRegionCode;

  const save = async () => {
    if (!data) return;
    const failure = await write.run(
      "save",
      () => service.setRegion(choice, data.version),
      fillCopy(t.saved, { region: nameOf(choice) }),
    );
    if (failure === null) {
      setConfirming(false);
      setChoice("");
    }
    if (failure === "invalid") setConfirming(false);
    await refresh("region");
  };

  return (
    <AdminShell {...props} section="region" info={account} heading={t.title}>
      {info.isError || (allowed && region.isError) ? (
        <Notice
          title={c.errorTitle}
          body={c.errorBody}
          action={{
            label: c.retry,
            onClick: () => {
              void info.refetch();
              void region.refetch();
            },
          }}
        />
      ) : !account ? (
        <LoadingRows label={c.loading} />
      ) : !allowed ? (
        <Notice title={c.forbiddenTitle} body={c.forbiddenBody} />
      ) : !data ? (
        <LoadingRows label={c.loading} />
      ) : (
        <div className="flex max-w-[520px] flex-col gap-3">
          <p className="m-0 text-nav">
            <span className="text-meta-foreground">{t.current}: </span>
            <b className="font-semibold">
              {data.defaultRegionCode ? nameOf(data.defaultRegionCode) : t.none}
            </b>
          </p>
          <div className="flex flex-col gap-1.5">
            <label htmlFor={id} className={FIELD_LABEL}>
              {t.choose}
            </label>
            <select
              id={id}
              value={choice}
              disabled={!writable}
              onChange={(event) => {
                setChoice(event.target.value);
                setConfirming(false);
                write.clear();
              }}
              className={cn(INPUT, FOCUS)}
            >
              <option value="">{t.chooseNone}</option>
              {data.supported.map((r) => (
                <option key={r.code} value={r.code}>
                  {r.name}
                </option>
              ))}
            </select>
          </div>
          {write.failure === "invalid" ||
          write.failure === "unsupported-region" ? (
            <Notice title={t.unsupported} />
          ) : null}
          <WriteOutcome
            copy={copy}
            failure={write.failure}
            done={write.done}
            skip={["invalid", "unsupported-region"]}
            onReload={() => {
              write.clear();
              setChoice("");
              setConfirming(false);
              void refresh("region");
            }}
          />
          {confirming && choice ? (
            <ConfirmPanel
              title={fillCopy(t.confirmTitle, { region: nameOf(choice) })}
              body={fillCopy(t.confirmBody, { region: nameOf(choice) })}
              confirm={t.confirm}
              cancel={c.cancel}
              busyLabel={t.saving}
              busy={write.pending === "save"}
              danger={false}
              onConfirm={() => void save()}
              onCancel={() => setConfirming(false)}
            />
          ) : writable ? (
            <div>
              <button
                type="button"
                disabled={unchanged}
                onClick={() => setConfirming(true)}
                className={cn(BTN_PRIMARY, FOCUS)}
              >
                {t.set}
              </button>
            </div>
          ) : (
            <span className="text-crumb text-meta-foreground">
              {t.memberReadOnly}
            </span>
          )}
        </div>
      )}
    </AdminShell>
  );
}
