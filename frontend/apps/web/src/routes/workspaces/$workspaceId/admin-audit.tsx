import { useCallback, useMemo, useState } from "react";
import { useRouter } from "@tanstack/react-router";
import {
  AccountAuditSurface,
  createUseAccountAdminOverview,
  createUseAccountAudit,
  useAccountAdminCopy,
  type AccountAuditArea,
  type AccountAuditState,
  type AccountAuditWindow,
} from "@notrelix/features-account";
import { useLocale } from "@notrelix/i18n";
import { useAppRuntime } from "@notrelix/runtime-web";
import { useRouteWorkspaceId } from "./account/use-account-pages";

export function AccountAuditPage() {
  const { api: runtimeClient } = useAppRuntime();
  const copy = useAccountAdminCopy();
  const { locale } = useLocale();
  const router = useRouter();
  const workspaceId = useRouteWorkspaceId();
  const [area, setArea] = useState<AccountAuditArea>("all");
  const [window, setWindow] = useState<AccountAuditWindow>("all");

  const hooks = useMemo(() => {
    const deps = {
      api: runtimeClient.api,
      endpoints: runtimeClient.endpoints,
    };
    return {
      useOverview: createUseAccountAdminOverview(deps),
      useAudit: createUseAccountAudit(deps),
    };
  }, [runtimeClient]);
  const overviewQuery = hooks.useOverview(workspaceId);
  const overview = overviewQuery.overview;
  const role = overview?.account.myRole;
  const allowed = role === "Owner" || role === "Admin";
  const audit = hooks.useAudit(area, window, allowed);

  const state = useMemo<AccountAuditState>(() => {
    if (overviewQuery.isError || audit.isError) return { status: "error" };
    if (!overview) return { status: "loading" };
    if (!allowed) return { status: "forbidden" };
    if (!audit.entries) return { status: "loading" };
    return {
      status: "ready",
      entries: audit.entries,
      hasMore: audit.hasMore,
      isFetchingMore: audit.isFetchingMore,
      isMoreError: audit.isMoreError,
    };
  }, [overview, overviewQuery.isError, allowed, audit]);

  // Built from parts: vi-VN alone formats the day as "28-11".
  const parts = useMemo(
    () =>
      new Intl.DateTimeFormat(locale === "vi" ? "vi-VN" : "en-GB", {
        day: "2-digit",
        month: "2-digit",
        hour: "2-digit",
        minute: "2-digit",
        hourCycle: "h23",
      }),
    [locale],
  );
  const formatTime = useCallback(
    (iso: string) => {
      const at = Object.fromEntries(
        parts
          .formatToParts(new Date(iso))
          .map((part) => [part.type, part.value]),
      );
      return `${at.day ?? ""}/${at.month ?? ""} · ${at.hour ?? ""}:${at.minute ?? ""}`;
    },
    [parts],
  );

  const base = `/workspaces/${workspaceId}`;
  return (
    <AccountAuditSurface
      copy={copy}
      state={state}
      overview={overview}
      links={{
        overview: `${base}/admin`,
        workspaces: `${base}/account/workspaces`,
        billing: `${base}/billing`,
        roles: `${base}/admin/roles`,
      }}
      area={area}
      window={window}
      formatTime={formatTime}
      onArea={setArea}
      onWindow={setWindow}
      onMore={() => void audit.fetchMore()}
      onRetry={() => {
        if (overviewQuery.isError) void overviewQuery.refetch();
        void audit.refetch();
      }}
      onHome={() => void router.navigate({ to: base })}
      onNavigate={(to) => void router.navigate({ to })}
    />
  );
}
