import { useMemo } from "react";
import { useNavigate } from "@tanstack/react-router";
import type {
  SetupFrameProps,
  SetupSection,
} from "@notrelix/features-workspace/web";
import {
  buildSpaceIndex,
  isWorkspaceAdmin,
} from "@notrelix/features-workspace/core";
import { useWorkspaceContext } from "@/providers/workspace-provider";
import { useShellNavigation } from "./use-shell-navigation";
import { useTeamHooks } from "./use-workspace-teams";
import { useSpaceHooks } from "./use-workspace-spaces";
import { useWorkspaceViewer } from "./use-workspace-viewer";

/**
 * The frame of "Thiết lập workspace" for a page: the workspace, the active
 * section, the counts beside the sections and where each section lives.
 * General, Members, Integrations and Plans and billing point at the pages that exist;
 * Departments has none yet and is drawn inert.
 */
export function useSetupFrame(active: SetupSection): SetupFrameProps {
  const { workspaceId, workspace } = useWorkspaceContext();
  const navigation = useShellNavigation();
  const navigate = useNavigate();
  const teams = useTeamHooks().useTeams(workspaceId);
  const tree = useSpaceHooks().useSpaceTree(workspaceId);
  // The access check is open to the workspace Owner and Admin only.
  const admin = isWorkspaceAdmin(useWorkspaceViewer(workspaceId).role);
  return useMemo(() => {
    const link = (
      destination: Parameters<typeof navigation.getHref>[0],
    ): SetupFrameProps["links"]["general"] => ({
      href: navigation.getHref(destination),
      onNavigate: () => navigation.onNavigate(destination),
    });
    const departments = (
      buildSpaceIndex(tree.data ?? []).children.get(null) ?? []
    ).filter((space) => !space.isArchived).length;
    return {
      workspaceId,
      workspaceName: workspace?.name ?? "",
      active,
      mobileSubset: admin,
      counts: {
        members: workspace?.memberCount ?? null,
        teams: teams.data
          ? teams.data.filter((team) => team.status === "Active").length
          : null,
        departments: tree.data ? departments : null,
      },
      links: {
        general: link({ section: "settings" }),
        members: link({ section: "members" }),
        teams: link({ section: "teams" }),
        departments: null,
        access: admin
          ? {
              href: `/workspaces/${encodeURIComponent(workspaceId)}/access`,
              onNavigate: () =>
                void navigate({
                  to: "/workspaces/$workspaceId/access",
                  params: { workspaceId },
                } as never),
            }
          : null,
        sharing: link({ section: "security" }),
        integrations: {
          href: `/workspaces/${encodeURIComponent(workspaceId)}/integrations`,
          onNavigate: () =>
            void navigate({
              to: "/workspaces/$workspaceId/integrations",
              params: { workspaceId },
            } as never),
        },
        // Automations, roles, API tokens and the audit log are for the workspace Owner and Admin only (an Admin sees
        // the token limit read-only).
        ...(admin
          ? {
              roles: {
                href: `/workspaces/${encodeURIComponent(workspaceId)}/admin/roles`,
                onNavigate: () =>
                  void navigate({
                    to: "/workspaces/$workspaceId/admin/roles",
                    params: { workspaceId },
                  } as never),
              },
              tokens: {
                href: `/workspaces/${encodeURIComponent(workspaceId)}/token-policy`,
                onNavigate: () =>
                  void navigate({
                    to: "/workspaces/$workspaceId/token-policy",
                    params: { workspaceId },
                  } as never),
              },
              automations: {
                href: `/workspaces/${encodeURIComponent(workspaceId)}/automations`,
                onNavigate: () =>
                  void navigate({
                    to: "/workspaces/$workspaceId/automations",
                    params: { workspaceId },
                  } as never),
              },
              audit: {
                href: `/workspaces/${encodeURIComponent(workspaceId)}/audit`,
                onNavigate: () =>
                  void navigate({
                    to: "/workspaces/$workspaceId/audit",
                    params: { workspaceId },
                  } as never),
              },
            }
          : {}),
        billing: link({ section: "billing" }),
      },
    };
  }, [
    active,
    admin,
    navigate,
    navigation,
    teams.data,
    tree.data,
    workspace,
    workspaceId,
  ]);
}
