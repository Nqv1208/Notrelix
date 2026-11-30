import { createRoute } from "@tanstack/react-router";
import { workspaceRoute } from "./base.routes";
import { AccountAdminPage } from "../../routes/workspaces/$workspaceId/admin";

/** Account administration (UC-ACC-H01), for the Account Owner and Account Admin. */
export const accountAdminRoute = createRoute({
  getParentRoute: () => workspaceRoute,
  path: "/admin",
  component: AccountAdminPage,
});
