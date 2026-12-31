import * as React from "react";
import { useAccountId } from "@notrelix/query";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Skeleton } from "@notrelix/ui-web";
import type { AccountService } from "../../core/api/account.service";
import type { ScimToken, ScimWorkspaceRole } from "../../core/scim";
import { ssoFailureOf } from "../../core/sso";
import { accountQueryKeys } from "../../query/keys";
import {
  BTN,
  BTN_DANGER,
  BTN_PRIMARY,
  INPUT,
  LoadError,
  Note,
  SELECT_SM,
  Tag,
} from "../shared/account-parts";
import { fillCopy } from "../shared/account-surface-model";
import type { AccountSecurityCopy } from "./account-security.copy";

const BLOCK = "flex flex-col gap-2 border-t border-line px-4 py-3";
const HINT = "text-xs leading-[1.45] text-meta-foreground";
const ERROR = "text-xs leading-[1.45] text-danger-text";

/**
 * Directory provisioning (SCIM): turn it on, copy the address and the token once, rotate or revoke, choose where
 * provisioned people go, and read the last sync and the recent failures.
 */
export function AccountScimSection({
  copy,
  service,
  plans,
}: {
  copy: AccountSecurityCopy;
  service: AccountService;
  plans?: { readonly href: string; readonly open: () => void };
}) {
  const t = copy.scim;
  const titleId = React.useId();
  const accountId = useAccountId();
  const queryClient = useQueryClient();
  const key = accountQueryKeys.scim(accountId);
  const query = useQuery({
    queryKey: key,
    queryFn: () => service.getScim(),
    retry: false,
  });
  const [token, setToken] = React.useState<ScimToken | null>(null);
  const [confirming, setConfirming] = React.useState<
    "rotate" | "revoke" | null
  >(null);
  const [busy, setBusy] = React.useState(false);
  const [error, setError] = React.useState<string | null>(null);
  const [saved, setSaved] = React.useState(false);
  const [draft, setDraft] = React.useState<{
    ids: readonly string[];
    role: ScimWorkspaceRole;
  } | null>(null);

  const data = query.data;
  const forbidden = query.isError && ssoFailureOf(query.error) === "forbidden";

  const run = async (call: () => Promise<void>) => {
    setBusy(true);
    setError(null);
    setSaved(false);
    try {
      await call();
      await queryClient.invalidateQueries({ queryKey: key });
    } catch (failure) {
      const kind = ssoFailureOf(failure);
      setError(
        kind === "forbidden"
          ? t.forbidden
          : kind === "plan"
            ? t.planRequired
            : t.failed,
      );
    } finally {
      setBusy(false);
      setConfirming(null);
    }
  };

  const issue = () => run(async () => setToken(await service.issueScimToken()));
  const revoke = () =>
    run(async () => {
      await service.revokeScimToken();
      setToken(null);
    });

  const chosen = draft?.ids ?? data?.defaultWorkspaceIds ?? [];
  const role = draft?.role ?? data?.defaultWorkspaceRole ?? "Member";

  return (
    <section
      aria-labelledby={titleId}
      data-f="scim"
      className="rounded-[12px] border border-line bg-popover dark:bg-card"
    >
      <div className="flex items-center gap-2.5 px-4 py-[13px] max-sm:flex-wrap max-sm:gap-y-1">
        <h3
          id={titleId}
          className="m-0 text-body leading-[1.45] font-semibold text-foreground"
        >
          {t.title}
        </h3>
        {data && !forbidden ? (
          <Tag tone={data.on ? "ok" : "neutral"}>{data.on ? t.on : t.off}</Tag>
        ) : null}
      </div>

      {forbidden ? (
        <div className={BLOCK}>
          <Note>{t.forbidden}</Note>
        </div>
      ) : query.isError && !data ? (
        <div className={BLOCK}>
          <LoadError
            message={t.loadError}
            retry={copy.retry}
            onRetry={() => void query.refetch()}
          />
        </div>
      ) : !data ? (
        <div role="status" className={BLOCK}>
          <span className="sr-only">{t.loading}</span>
          <Skeleton className="h-4 w-2/3" />
          <Skeleton className="h-4 w-1/2" />
        </div>
      ) : (
        <>
          <div className={BLOCK}>
            <p className={HINT}>{t.lede}</p>
            {data.planIncluded === false ? (
              <Note>
                {data.on ? t.planLost : t.planRequired}{" "}
                {plans ? (
                  <a
                    href={plans.href}
                    className="font-semibold text-link hover:underline"
                    onClick={(event) => {
                      event.preventDefault();
                      plans.open();
                    }}
                  >
                    {t.seePlans}
                  </a>
                ) : null}
              </Note>
            ) : data.planIncluded === null ? (
              <Note>{t.planUnknown}</Note>
            ) : null}
            {!data.on && !data.hasVerifiedDomain ? (
              <Note>{t.domainRequired}</Note>
            ) : null}

            {token ? (
              <div className="flex flex-col gap-2">
                <Note>{t.tokenOnce}</Note>
                <Secret label={t.url} value={token.baseUrl} copy={t} />
                <Secret label={t.token} value={token.token} copy={t} />
              </div>
            ) : data.on ? (
              <Secret label={t.url} value={data.baseUrl} copy={t} />
            ) : null}

            {confirming ? (
              <div className="flex flex-col gap-2">
                <p className={ERROR}>
                  {confirming === "rotate" ? t.rotateWarning : t.revokeWarning}
                </p>
                <div className="flex flex-wrap gap-2">
                  <button
                    type="button"
                    className={BTN_DANGER}
                    disabled={busy}
                    onClick={() =>
                      void (confirming === "rotate" ? issue() : revoke())
                    }
                  >
                    {confirming === "rotate" ? t.rotate : t.revoke}
                  </button>
                  <button
                    type="button"
                    className={BTN}
                    disabled={busy}
                    onClick={() => setConfirming(null)}
                  >
                    {t.cancel}
                  </button>
                </div>
              </div>
            ) : (
              <div className="flex flex-wrap gap-2">
                {data.on ? (
                  <>
                    <button
                      type="button"
                      className={BTN}
                      disabled={busy}
                      onClick={() => setConfirming("rotate")}
                    >
                      {t.rotate}
                    </button>
                    <button
                      type="button"
                      className={BTN}
                      disabled={busy}
                      onClick={() => setConfirming("revoke")}
                    >
                      {t.revoke}
                    </button>
                  </>
                ) : (
                  <button
                    type="button"
                    className={BTN_PRIMARY}
                    disabled={
                      busy ||
                      data.planIncluded !== true ||
                      !data.hasVerifiedDomain
                    }
                    onClick={() => void issue()}
                  >
                    {t.turnOn}
                  </button>
                )}
              </div>
            )}
            {error ? (
              <p role="alert" className={ERROR}>
                {error}
              </p>
            ) : null}
          </div>

          {data.on ? (
            <>
              <fieldset className={`m-0 border-x-0 border-b-0 ${BLOCK}`}>
                <legend className="sr-only">{t.workspaces}</legend>
                <span aria-hidden className="text-compact font-semibold">
                  {t.workspaces}
                </span>
                <p className={HINT}>{t.workspacesHint}</p>
                {data.workspaces.length === 0 ? (
                  <p className={HINT}>{t.noWorkspaces}</p>
                ) : (
                  data.workspaces.map((workspace) => (
                    <label
                      key={workspace.id}
                      className="flex min-h-7 items-center gap-2 text-compact max-md:min-h-11"
                    >
                      <input
                        type="checkbox"
                        checked={chosen.includes(workspace.id)}
                        onChange={(event) => {
                          setSaved(false);
                          setDraft({
                            role,
                            ids: event.target.checked
                              ? [...chosen, workspace.id]
                              : chosen.filter((id) => id !== workspace.id),
                          });
                        }}
                      />
                      {workspace.name}
                    </label>
                  ))
                )}
                <label className="flex flex-wrap items-center gap-2 text-compact">
                  {t.role}
                  <select
                    className={SELECT_SM}
                    value={role}
                    onChange={(event) => {
                      setSaved(false);
                      setDraft({
                        ids: chosen,
                        role: event.target.value as ScimWorkspaceRole,
                      });
                    }}
                  >
                    <option value="Member">{t.roleMember}</option>
                    <option value="Viewer">{t.roleViewer}</option>
                  </select>
                </label>
                <div className="flex items-center gap-2">
                  <button
                    type="button"
                    className={BTN}
                    disabled={busy || !draft}
                    onClick={() =>
                      void run(async () => {
                        await service.setScimWorkspaces(chosen, role);
                        setDraft(null);
                        setSaved(true);
                      })
                    }
                  >
                    {t.save}
                  </button>
                  {saved ? (
                    <span role="status" className={HINT}>
                      {t.savedMessage}
                    </span>
                  ) : null}
                </div>
              </fieldset>

              <div className={BLOCK}>
                <p className={HINT}>
                  {data.lastSyncAt
                    ? fillCopy(t.lastSync, {
                        when: new Date(data.lastSyncAt).toLocaleString(
                          t.dateLocale,
                        ),
                      })
                    : t.neverSynced}
                </p>
                {data.recentFailures.length > 0 ? (
                  <>
                    <span className="text-compact font-semibold">
                      {t.failures}
                    </span>
                    <ul className="m-0 flex list-none flex-col gap-1 p-0">
                      {data.recentFailures.map((failure) => (
                        <li
                          key={`${failure.at}${failure.message}`}
                          className={ERROR}
                        >
                          {new Date(failure.at).toLocaleString(t.dateLocale)}
                          {" · "}
                          {failure.message}
                        </li>
                      ))}
                    </ul>
                  </>
                ) : null}
              </div>
            </>
          ) : null}
        </>
      )}
    </section>
  );
}

function Secret({
  label,
  value,
  copy,
}: {
  label: string;
  value: string;
  copy: AccountSecurityCopy["scim"];
}) {
  const [state, setState] = React.useState<"idle" | "copied" | "failed">(
    "idle",
  );
  return (
    <div className="flex flex-wrap items-center gap-2">
      <label className="flex min-w-0 flex-1 flex-col gap-1 text-compact">
        {label}
        <input
          readOnly
          className={INPUT}
          value={value}
          onFocus={(event) => event.target.select()}
        />
      </label>
      <button
        type="button"
        className={`${BTN} self-end`}
        aria-label={fillCopy(copy.copyNamed, { name: label })}
        onClick={() =>
          void (async () => {
            try {
              await navigator.clipboard.writeText(value);
              setState("copied");
            } catch {
              setState("failed");
            }
          })()
        }
      >
        {state === "copied"
          ? copy.copied
          : state === "failed"
            ? copy.copyFailed
            : copy.copy}
      </button>
    </div>
  );
}
