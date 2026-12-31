import { useMemo } from "react";
import { useQuery } from "@tanstack/react-query";
import { isWorkspaceAdmin } from "@notrelix/features-workspace/core";
import {
  useWorkspaceTeamsCopy,
  WorkspaceSetupFrame,
} from "@notrelix/features-workspace/web";
import {
  useWorkspaceBoards,
  useWorkspaceWideAutomations,
} from "@notrelix/work-management-state";
import {
  useBoardSettingsCopy,
  WorkspaceAutomationsPage,
} from "@notrelix/work-management-web";
import { useWorkspaceContext } from "@/providers/workspace-provider";
import { useSetupFrame } from "@/shell/workspace/use-setup-frame";
import { useWorkspaceViewer } from "@/shell/workspace/use-workspace-viewer";
import {
  capabilitiesQuery,
  useBillingApi,
  useBillingLinks,
} from "./billing/use-billing";
import {
  integrationsKeys,
  useIntegrationsApi,
} from "./integrations/use-integrations";

/**
 * Automations of the workspace setup (Owner and Admin): the rules of every board and the rules of no board, and the
 * rule of the whole workspace that calls an n8n webhook. A member sees the denied state, as the server would answer.
 */
export function AutomationsPage() {
  const { workspaceId } = useWorkspaceContext();
  const teamsCopy = useWorkspaceTeamsCopy();
  const copy = useBoardSettingsCopy().automations.rules;
  const frame = useSetupFrame("automations");
  const viewer = useWorkspaceViewer(workspaceId);
  const admin = isWorkspaceAdmin(viewer.role);
  const automations = useWorkspaceWideAutomations(workspaceId);
  const boards = useWorkspaceBoards(workspaceId);
  const billing = useBillingApi();
  const billingLinks = useBillingLinks();
  // UC-AUT-M03: the server shows the limit only to the Owner; an Admin reads the reason when a rule is refused.
  const seesBilling = viewer.role === "owner";
  const capabilities = useQuery({
    ...capabilitiesQuery(billing, workspaceId),
    enabled: seesBilling,
  });
  const ruleLimit = capabilities.data?.find(
    (row) => row.code === "AUTOMATION_RULE",
  );
  const integrations = useIntegrationsApi();
  const repositories = useQuery({
    queryKey: integrationsKeys.repositories(workspaceId),
    queryFn: () => integrations.listRepositories(workspaceId),
    enabled: admin,
    retry: false,
  });
  const boardChoices = useMemo(
    () =>
      (boards.data ?? []).map((board) => ({ id: board.id, name: board.title })),
    [boards.data],
  );
  // The role is known and is not Owner or Admin: the server would refuse the list, so say so at once.
  const state =
    (viewer.role !== null && !admin) || automations.forbidden
      ? "forbidden"
      : automations.isError
        ? "error"
        : automations.isLoading
          ? "loading"
          : "ready";
  return (
    <WorkspaceSetupFrame copy={teamsCopy} frame={frame} title={copy.page.title}>
      <div className="mx-auto w-full max-w-4xl px-6 py-6 max-md:px-4">
        <WorkspaceAutomationsPage
          copy={copy}
          state={state}
          rules={automations.rules}
          boards={boardChoices}
          onReload={() => void automations.refetch()}
          onCreate={automations.createWebhookRule}
          onCreateSlack={automations.createSlackRule}
          slackConnections={automations.slackConnections}
          providerEvents={(repositories.data ?? []).map((link) => ({
            repositoryId: link.id,
            repository: link.repository,
            events: link.events,
          }))}
          integrationsHref={`/workspaces/${encodeURIComponent(workspaceId)}/integrations`}
          onSetEnabled={async (rule, enabled) => {
            const result = await automations.setEnabled(rule, enabled);
            if (seesBilling) void capabilities.refetch();
            return result;
          }}
          billingHref={billingLinks.overview.href}
          {...(typeof ruleLimit?.limit === "number"
            ? { planLimit: { used: ruleLimit.used, limit: ruleLimit.limit } }
            : {})}
          pause={{
            ...automations.automationSwitch,
            onSetPaused: automations.setPaused,
          }}
          openRuleId={automations.openRuleId}
          onOpenRuns={automations.openRuns}
          runs={{
            runs: automations.runs,
            onReloadRuns: automations.reloadRuns,
            onCancelRun: automations.cancelRun,
            onRerunStep: automations.rerunStep,
          }}
        />
      </div>
    </WorkspaceSetupFrame>
  );
}
