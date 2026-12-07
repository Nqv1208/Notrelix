import * as React from "react";
import { useAccountId } from "@notrelix/query";
import { useQuery } from "@tanstack/react-query";
import { cn } from "@notrelix/ui-web";

import type { WorkspaceRoute } from "../../core/administration";
import { accountQueryKeys } from "../../query/keys";
import {
  BTN,
  BTN_PRIMARY,
  BTN_SM,
  FOCUS,
  INPUT,
  LINK_BUTTON_DANGER,
  Tag,
} from "../shared/account-parts";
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

const SLUG = /^[a-z0-9](?:[a-z0-9-]*[a-z0-9])?$/;

/** Workspace routes: address, linked workspace, default. Create grows in place; delete confirms. */
export function AccountRoutesSurface(props: AdministrationProps) {
  const { copy, service } = props;
  const t = copy.administration.routes;
  const c = copy.administration.common;
  const accountId = useAccountId();
  const info = useAdminInfo(service);
  const account = info.data;
  const allowed = account?.myRole === "Owner" || account?.myRole === "Admin";
  const writable = allowed && account?.status === "Active";
  const routes = useQuery({
    queryKey: accountQueryKeys.routes(accountId),
    queryFn: () => service.listRoutes(),
    enabled: allowed,
    retry: false,
  });
  const refresh = useRefreshAdmin();
  const write = useWrite();
  const [adding, setAdding] = React.useState(false);
  const [slug, setSlug] = React.useState("");
  const [workspaceId, setWorkspaceId] = React.useState("");
  const [asDefault, setAsDefault] = React.useState(false);
  const [tried, setTried] = React.useState(false);
  const [deleting, setDeleting] = React.useState<WorkspaceRoute | null>(null);
  const [rowNote, setRowNote] = React.useState<{
    id: string;
    text: string;
  } | null>(null);
  const ids = React.useId();
  const data = routes.data;
  const workspaceName = (id: string | null) =>
    id ? (data?.workspaces.find((w) => w.id === id)?.name ?? id) : t.unlinked;
  const slugError = tried && !SLUG.test(slug.trim()) ? t.slugInvalid : null;

  const reload = () => {
    write.clear();
    setRowNote(null);
    void refresh("routes");
  };
  const create = async (event: React.FormEvent) => {
    event.preventDefault();
    setTried(true);
    if (!SLUG.test(slug.trim())) return;
    const failure = await write.run(
      "create",
      () =>
        service.createRoute({
          slug: slug.trim(),
          workspaceId: workspaceId || undefined,
          isDefault: asDefault,
        }),
      fillCopy(t.created, { slug: slug.trim() }),
    );
    if (failure === null) {
      setSlug("");
      setWorkspaceId("");
      setAsDefault(false);
      setTried(false);
      setAdding(false);
    }
    await refresh("routes");
  };
  const change = async (
    route: WorkspaceRoute,
    kind: "Link" | "Unlink" | "MakeDefault" | "Delete",
    target?: string,
  ) => {
    setRowNote(null);
    const failure = await write.run(
      route.id,
      () => service.changeRoute(route.id, kind, route.version, target),
      fillCopy(kind === "Delete" ? t.deleted : t.changed, { slug: route.slug }),
    );
    if (failure === null) setDeleting(null);
    if (failure === "stale")
      setRowNote({
        id: route.id,
        text: fillCopy(t.stale, { slug: route.slug }),
      });
    await refresh("routes");
  };
  const note =
    write.failure === "slug-taken"
      ? fillCopy(t.slugTaken, { slug: slug.trim() })
      : write.failure === "workspace-foreign"
        ? t.foreign
        : null;

  return (
    <AdminShell {...props} section="routes" info={account} heading={t.title}>
      {info.isError || (allowed && routes.isError) ? (
        <Notice
          title={c.errorTitle}
          body={c.errorBody}
          action={{
            label: c.retry,
            onClick: () => {
              void info.refetch();
              void routes.refetch();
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
        <>
          {writable && !adding ? (
            <div>
              <button
                type="button"
                onClick={() => {
                  setAdding(true);
                  write.clear();
                }}
                className={cn(BTN_PRIMARY, FOCUS)}
              >
                {t.add}
              </button>
            </div>
          ) : null}
          {adding ? (
            <form
              noValidate
              aria-label={t.add}
              onSubmit={(event) => void create(event)}
              className={cn(
                "flex flex-col gap-3 rounded-[12px] border border-line-strong p-4",
                PANEL,
              )}
            >
              <div className="grid grid-cols-2 gap-3 max-md:grid-cols-1">
                <div className="flex flex-col gap-1.5">
                  <label htmlFor={`${ids}-slug`} className={FIELD_LABEL}>
                    {t.slugLabel}
                  </label>
                  <input
                    id={`${ids}-slug`}
                    value={slug}
                    autoComplete="off"
                    aria-invalid={slugError || note ? true : undefined}
                    onChange={(event) => {
                      setSlug(event.target.value);
                      write.clear();
                    }}
                    className={cn(INPUT, FOCUS)}
                  />
                  {slugError ? (
                    <span role="alert" className="text-xs text-danger-text">
                      {slugError}
                    </span>
                  ) : null}
                </div>
                <div className="flex flex-col gap-1.5">
                  <label htmlFor={`${ids}-ws`} className={FIELD_LABEL}>
                    {t.workspaceLabel}
                  </label>
                  <select
                    id={`${ids}-ws`}
                    value={workspaceId}
                    onChange={(event) => {
                      setWorkspaceId(event.target.value);
                      write.clear();
                    }}
                    className={cn(INPUT, FOCUS)}
                  >
                    <option value="">{t.unlinked}</option>
                    {data.workspaces.map((w) => (
                      <option key={w.id} value={w.id}>
                        {w.name}
                      </option>
                    ))}
                  </select>
                </div>
              </div>
              <label className="flex items-center gap-2 text-compact">
                <input
                  type="checkbox"
                  checked={asDefault}
                  onChange={(event) => setAsDefault(event.target.checked)}
                />
                {t.makeDefault}
              </label>
              {note ? <Notice title={note} /> : null}
              <WriteOutcome
                copy={copy}
                failure={write.failure}
                done={null}
                skip={["slug-taken", "workspace-foreign"]}
                onReload={reload}
              />
              <div className="flex gap-2">
                <button
                  type="submit"
                  disabled={write.pending === "create"}
                  className={cn(BTN_PRIMARY, FOCUS)}
                >
                  {write.pending === "create" ? t.creating : t.create}
                </button>
                <button
                  type="button"
                  onClick={() => {
                    setAdding(false);
                    setTried(false);
                    write.clear();
                  }}
                  className={cn(BTN, FOCUS)}
                >
                  {c.cancel}
                </button>
              </div>
            </form>
          ) : (
            <WriteOutcome
              copy={copy}
              failure={write.failure}
              done={write.done}
              onReload={reload}
            />
          )}
          {data.routes.length === 0 ? (
            <div
              className={cn(
                "flex flex-col items-center gap-1 rounded-[12px] border border-dashed border-line-strong px-6 py-8 text-center",
                PANEL,
              )}
            >
              <b className="text-body font-[650]">{t.emptyTitle}</b>
              <p className="m-0 text-compact text-meta-foreground">
                {t.emptyBody}
              </p>
            </div>
          ) : (
            <ul
              aria-label={t.listLabel}
              className={cn(
                "m-0 list-none rounded-[12px] border border-line p-0",
                PANEL,
              )}
            >
              {data.routes.map((route, index) => {
                const busy = write.pending === route.id;
                return (
                  <li
                    key={route.id}
                    className={cn(
                      "flex flex-wrap items-center gap-3 px-4 py-2.5",
                      index > 0 && "border-t border-line",
                    )}
                  >
                    <span className="flex min-w-[160px] flex-1 flex-col">
                      <span className="flex items-center gap-2 text-nav font-semibold">
                        {route.slug}
                        {route.isDefault ? (
                          <Tag tone="accent">{t.defaultTag}</Tag>
                        ) : null}
                      </span>
                      <small className="text-crumb text-meta-foreground">
                        {workspaceName(route.workspaceId)}
                      </small>
                    </span>
                    {writable ? (
                      <span className="flex flex-wrap items-center gap-2">
                        <select
                          aria-label={fillCopy(t.linkFor, { slug: route.slug })}
                          value={route.workspaceId ?? ""}
                          disabled={busy}
                          onChange={(event) =>
                            event.target.value
                              ? void change(route, "Link", event.target.value)
                              : void change(route, "Unlink")
                          }
                          className={cn(
                            "h-8 min-w-[150px] rounded-[7px] border border-line-strong bg-popover px-2 text-compact dark:bg-card",
                            FOCUS,
                          )}
                        >
                          <option value="">{t.unlinked}</option>
                          {data.workspaces.map((w) => (
                            <option key={w.id} value={w.id}>
                              {w.name}
                            </option>
                          ))}
                        </select>
                        {route.isDefault ? null : (
                          <button
                            type="button"
                            disabled={busy}
                            aria-label={fillCopy(t.makeDefaultFor, {
                              slug: route.slug,
                            })}
                            onClick={() => void change(route, "MakeDefault")}
                            className={cn(BTN_SM, FOCUS)}
                          >
                            {t.defaultTag}
                          </button>
                        )}
                        <button
                          type="button"
                          disabled={busy}
                          aria-label={fillCopy(t.deleteFor, {
                            slug: route.slug,
                          })}
                          onClick={() => setDeleting(route)}
                          className={cn(LINK_BUTTON_DANGER, FOCUS)}
                        >
                          {t.delete}
                        </button>
                      </span>
                    ) : null}
                    {rowNote?.id === route.id ? (
                      <span
                        role="alert"
                        className="basis-full text-xs text-danger-text"
                      >
                        {rowNote.text}
                      </span>
                    ) : null}
                  </li>
                );
              })}
            </ul>
          )}
          {deleting ? (
            <ConfirmPanel
              title={fillCopy(t.deleteTitle, { slug: deleting.slug })}
              body={t.deleteBody}
              confirm={t.confirmDelete}
              cancel={t.keep}
              busyLabel={c.loading}
              busy={write.pending === deleting.id}
              onConfirm={() => void change(deleting, "Delete")}
              onCancel={() => setDeleting(null)}
            />
          ) : null}
        </>
      )}
    </AdminShell>
  );
}
