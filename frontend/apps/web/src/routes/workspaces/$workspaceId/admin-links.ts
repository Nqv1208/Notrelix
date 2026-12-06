import type { AccountAdminLinks } from "@notrelix/features-account";

/** Every Account administration section as a link, for the nav of each page. */
export function accountAdminLinks(workspaceId: string): AccountAdminLinks {
  const base = `/workspaces/${workspaceId}`;
  return {
    overview: `${base}/admin`,
    workspaces: `${base}/account/workspaces`,
    billing: `${base}/billing`,
    roles: `${base}/admin/roles`,
    audit: `${base}/admin/audit`,
    general: `${base}/admin/general`,
    members: `${base}/admin/members`,
    region: `${base}/admin/region`,
    routes: `${base}/admin/routes`,
    danger: `${base}/admin/danger`,
  };
}
