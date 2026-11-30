import { createRoute } from "@tanstack/react-router";
import { workspaceRoute } from "./base.routes";
import { AccountAdminPage } from "../../routes/workspaces/$workspaceId/admin";

export const accountAdminRoute = createRoute({
  getParentRoute: () => workspaceRoute,
  path: "/admin",
  component: AccountAdminPage,
});
