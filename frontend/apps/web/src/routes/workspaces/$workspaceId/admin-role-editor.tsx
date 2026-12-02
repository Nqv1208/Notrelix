import { useMemo } from "react";
import { useParams, useRouter } from "@tanstack/react-router";
import {
  AccountRoleEditorSurface,
  createUseAccountAdminOverview,
  createUseAccountRoles,
  createUseRoleSave,
  createUseRoleUsage,
  RoleUsagePanel,
  useAccountAdminCopy,
  type RoleEditorState,
} from "@notrelix/features-account";
import { useAppRuntime } from "@notrelix/runtime-web";
import { useRouteWorkspaceId } from "./account/use-account-pages";
import { usePermissionWords } from "./admin-roles";

export function AccountRoleUsagePage() {
  return <AccountRoleEditorPage tab="usage" />;
}

export function AccountRoleEditorPage({
  tab = "permissions",
}: {
  tab?: "permissions" | "usage";
}) {
  const { api: runtimeClient } = useAppRuntime();
  const copy = useAccountAdminCopy();
  const router = useRouter();
  const workspaceId = useRouteWorkspaceId();
  const roleId = useParams({ strict: false }).roleId ?? null;
  const words = usePermissionWords();

  const hooks = useMemo(() => {
    const deps = {
      api: runtimeClient.api,
      endpoints: runtimeClient.endpoints,
    };
    return {
      useOverview: createUseAccountAdminOverview(deps),
      useRoles: createUseAccountRoles(deps),
      useSave: createUseRoleSave(deps),
      useUsage: createUseRoleUsage(deps),
    };
  }, [runtimeClient]);
  const overviewQuery = hooks.useOverview(workspaceId);
  const overview = overviewQuery.overview;
  const myRole = overview?.account.myRole;
  const allowed = myRole === "Owner" || myRole === "Admin";
  const roles = hooks.useRoles(allowed);
  const save = hooks.useSave();
  const usage = hooks.useUsage(allowed && roleId ? roleId : null);

  const state = useMemo<RoleEditorState>(() => {
    if (overviewQuery.isError || roles.isError) return { status: "error" };
    if (!overview) return { status: "loading" };
    if (!allowed) return { status: "forbidden" };
    if (!roles.roles || !roles.catalog) return { status: "loading" };
    const role = roleId
      ? (roles.roles.find((r) => r.id === roleId) ?? null)
      : null;
    // An archived role is read-only; the list shows it instead.
    if (roleId && (!role || role.status === "Archived"))
      return { status: "not-found" };
    return {
      status: "ready",
      roles: roles.roles,
      catalog: roles.catalog,
      role,
    };
  }, [overview, overviewQuery.isError, allowed, roles, roleId]);

  const base = `/workspaces/${workspaceId}`;
  return (
    <AccountRoleEditorSurface
      copy={copy}
      state={state}
      overview={overview}
      links={{
        overview: `${base}/admin`,
        workspaces: `${base}/account/workspaces`,
        billing: `${base}/billing`,
        roles: `${base}/admin/roles`,
        audit: `${base}/admin/audit`,
      }}
      words={words}
      onRetry={() => {
        if (overviewQuery.isError) void overviewQuery.refetch();
        roles.refetch();
        roles.reload();
      }}
      onHome={() => void router.navigate({ to: base })}
      onNavigate={(to) => void router.navigate({ to })}
      onSave={(draft, role, idempotencyKey) =>
        save.mutateAsync({ draft, role, idempotencyKey })
      }
      tabs={
        roleId
          ? {
              active: tab,
              permissionsHref: `${base}/admin/roles/${roleId}`,
              usageHref: `${base}/admin/roles/${roleId}/usage`,
              usage: (
                <RoleUsagePanel
                  copy={copy}
                  overview={overview}
                  usage={usage.usage}
                  isError={usage.isError}
                  onRetry={usage.refetch}
                  membersHref={(id) => `/workspaces/${id}/members`}
                  onNavigate={(to) => void router.navigate({ to })}
                />
              ),
            }
          : null
      }
    />
  );
}
