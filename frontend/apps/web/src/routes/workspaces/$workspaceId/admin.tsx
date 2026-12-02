import { useCallback, useMemo } from "react";
import { useRouter } from "@tanstack/react-router";
import {
  AccountAdminSurface,
  createUseAccountAdminOverview,
  useAccountAdminCopy,
  type AccountAdminState,
} from "@notrelix/features-account";
import { useLocale } from "@notrelix/i18n";
import { useAppRuntime } from "@notrelix/runtime-web";
import { useRouteWorkspaceId } from "./account/use-account-pages";

// Roles have no page yet, so their entries stay unlinked.
export function AccountAdminPage() {
  const { api: runtimeClient } = useAppRuntime();
  const copy = useAccountAdminCopy();
  const { locale } = useLocale();
  const router = useRouter();
  const workspaceId = useRouteWorkspaceId();

  const useOverview = useMemo(
    () =>
      createUseAccountAdminOverview({
        api: runtimeClient.api,
        endpoints: runtimeClient.endpoints,
      }),
    [runtimeClient],
  );
  const { overview, isError, refetch } = useOverview(workspaceId);

  const state = useMemo<AccountAdminState>(() => {
    if (isError) return { status: "error" };
    if (!overview) return { status: "loading" };
    const role = overview.account.myRole;
    if (role !== "Owner" && role !== "Admin") return { status: "forbidden" };
    return { status: "ready", overview };
  }, [overview, isError]);

  // Built from parts: vi-VN alone formats the day as "28-10".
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
  const pieces = useCallback(
    (iso: string) => {
      const at = Object.fromEntries(
        parts
          .formatToParts(new Date(iso))
          .map((part) => [part.type, part.value]),
      );
      return {
        day: `${at.day ?? ""}/${at.month ?? ""}`,
        time: `${at.hour ?? ""}:${at.minute ?? ""}`,
      };
    },
    [parts],
  );
  const formatDay = useCallback((iso: string) => pieces(iso).day, [pieces]);
  const formatTime = useCallback(
    (iso: string) => {
      const at = pieces(iso);
      return `${at.day} · ${at.time}`;
    },
    [pieces],
  );

  const base = `/workspaces/${workspaceId}`;
  return (
    <AccountAdminSurface
      copy={copy}
      state={state}
      links={{
        workspaces: `${base}/account/workspaces`,
        billing: `${base}/billing`,
        roles: `${base}/admin/roles`,
        audit: `${base}/admin/audit`,
      }}
      formatDay={formatDay}
      formatTime={formatTime}
      onRetry={() => void refetch()}
      onHome={() => void router.navigate({ to: base })}
      onNavigate={(to) => void router.navigate({ to })}
    />
  );
}
