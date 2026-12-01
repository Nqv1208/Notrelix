import { useMemo } from "react";
import { useRouter } from "@tanstack/react-router";
import {
  AccountRolesSurface,
  createUseAccountAdminOverview,
  createUseAccountRoles,
  useAccountAdminCopy,
  type AccountRolesState,
  type PermissionWords,
} from "@notrelix/features-account";
import { permissionLabels } from "@notrelix/features-governance";
import { useLocale } from "@notrelix/i18n";
import { useAppRuntime } from "@notrelix/runtime-web";
import { useRouteWorkspaceId } from "./account/use-account-pages";

/** `ManageApiTokens` → "manageApiTokens", the key the Governance words use. */
function wordKey(name: string): string {
  return name.charAt(0).toLowerCase() + name.slice(1);
}

export function AccountRolesPage() {
  const { api: runtimeClient } = useAppRuntime();
  const copy = useAccountAdminCopy();
  const { locale } = useLocale();
  const router = useRouter();
  const workspaceId = useRouteWorkspaceId();

  const hooks = useMemo(() => {
    const deps = {
      api: runtimeClient.api,
      endpoints: runtimeClient.endpoints,
    };
    return {
      useOverview: createUseAccountAdminOverview(deps),
      useRoles: createUseAccountRoles(deps),
    };
  }, [runtimeClient]);
  const overviewQuery = hooks.useOverview(workspaceId);
  const overview = overviewQuery.overview;
  const role = overview?.account.myRole;
  const allowed = role === "Owner" || role === "Admin";
  const roles = hooks.useRoles(allowed);

  const state = useMemo<AccountRolesState>(() => {
    if (overviewQuery.isError || roles.isError) return { status: "error" };
    if (!overview) return { status: "loading" };
    if (!allowed) return { status: "forbidden" };
    if (!roles.roles || !roles.catalog) return { status: "loading" };
    return { status: "ready", roles: roles.roles, catalog: roles.catalog };
  }, [overview, overviewQuery.isError, allowed, roles]);

  const words = useMemo<PermissionWords>(() => {
    const labels = permissionLabels[locale === "vi" ? "vi" : "en"].permission;
    const actions: Record<string, unknown> = labels;
    const areas: Record<string, string> = labels.area;
    return {
      action: (action) => {
        const word = actions[wordKey(action)];
        return typeof word === "string" ? word : action;
      },
      area: (area) => areas[area] ?? area,
    };
  }, [locale]);

  const base = `/workspaces/${workspaceId}`;
  return (
    <AccountRolesSurface
      copy={copy}
      state={state}
      overview={overview}
      links={{
        overview: `${base}/admin`,
        workspaces: `${base}/account/workspaces`,
        billing: `${base}/billing`,
        audit: `${base}/admin/audit`,
      }}
      words={words}
      onRetry={() => {
        if (overviewQuery.isError) void overviewQuery.refetch();
        roles.refetch();
      }}
      onHome={() => void router.navigate({ to: base })}
      onNavigate={(to) => void router.navigate({ to })}
    />
  );
}
