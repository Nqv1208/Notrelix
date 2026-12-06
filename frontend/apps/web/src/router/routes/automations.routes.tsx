import { createRoute } from "@tanstack/react-router";
import { workspaceRoute } from "./base.routes";
import { AutomationsPage } from "../../routes/workspaces/$workspaceId/automations";

export const automationsRoute = createRoute({
  getParentRoute: () => workspaceRoute,
  path: "/automations",
  component: AutomationsPage,
});
