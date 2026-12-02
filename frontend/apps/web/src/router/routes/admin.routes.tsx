import { createRoute } from "@tanstack/react-router";
import { workspaceRoute } from "./base.routes";
import { AccountAdminPage } from "../../routes/workspaces/$workspaceId/admin";
import { AccountAuditPage } from "../../routes/workspaces/$workspaceId/admin-audit";
import { AccountRolesPage } from "../../routes/workspaces/$workspaceId/admin-roles";
import {
  AccountRoleEditorPage,
  AccountRoleUsagePage,
} from "../../routes/workspaces/$workspaceId/admin-role-editor";

export const accountAdminRoute = createRoute({
  getParentRoute: () => workspaceRoute,
  path: "/admin",
  component: AccountAdminPage,
});

export const accountAuditRoute = createRoute({
  getParentRoute: () => workspaceRoute,
  path: "/admin/audit",
  component: AccountAuditPage,
});

export const accountRolesRoute = createRoute({
  getParentRoute: () => workspaceRoute,
  path: "/admin/roles",
  component: AccountRolesPage,
});

export const accountRoleNewRoute = createRoute({
  getParentRoute: () => workspaceRoute,
  path: "/admin/roles/new",
  component: AccountRoleEditorPage,
});

export const accountRoleEditRoute = createRoute({
  getParentRoute: () => workspaceRoute,
  path: "/admin/roles/$roleId",
  component: AccountRoleEditorPage,
});

export const accountRoleUsageRoute = createRoute({
  getParentRoute: () => workspaceRoute,
  path: "/admin/roles/$roleId/usage",
  component: AccountRoleUsagePage,
});
