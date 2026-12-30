import { useCallback, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { workspaceQueryKey } from "@notrelix/query";
import type {
  CreateWorkspaceSlackRuleInput,
  CreateWorkspaceWebhookRuleInput,
  WorkspaceAutomationWriteResult,
  WorkspaceWideRuleDto,
} from "@notrelix/work-management-core";
import { useWorkManagementServices } from "../services";
import {
  automationWriteFailure,
  cancelFailure,
  rerunFailure,
} from "./use-workspace-automations";

const allKey = (workspaceId: string) =>
  workspaceQueryKey(workspaceId, "automation", "rules", "all");
const runsKey = (workspaceId: string, ruleId: string) =>
  workspaceQueryKey(workspaceId, "automation", "runs", ruleId);

function isForbidden(error: unknown): boolean {
  return (
    typeof error === "object" &&
    error !== null &&
    "kind" in error &&
    error.kind === "forbidden"
  );
}

/**
 * The workspace Automation page (Owner and Admin): the rules of every board and the rules of no board, a rule of the
 * whole workspace that calls an n8n webhook, its switch, and the run history of the rule that is open. Nothing is
 * claimed on a board: the workspace permission is the authority here.
 */
export function useWorkspaceWideAutomations(workspaceId: string) {
  const { workspaceAutomations } = useWorkManagementServices();
  const queryClient = useQueryClient();
  const [openRuleId, setOpenRuleId] = useState<string | null>(null);

  const rules = useQuery({
    queryKey: allKey(workspaceId),
    queryFn: () => workspaceAutomations.listAll(workspaceId),
    enabled: Boolean(workspaceId),
    staleTime: 0,
    retry: false,
  });
  const runs = useQuery({
    queryKey: runsKey(workspaceId, openRuleId ?? "-"),
    queryFn: () => workspaceAutomations.runs(null, openRuleId!),
    enabled: Boolean(workspaceId && openRuleId),
    staleTime: 0,
    retry: false,
  });
  const slackConnections = useQuery({
    queryKey: workspaceQueryKey(workspaceId, "automation", "slack-connections"),
    queryFn: () => workspaceAutomations.slackConnections(workspaceId),
    enabled: Boolean(workspaceId),
    staleTime: 0,
    retry: false,
  });
  const automationSwitch = useQuery({
    queryKey: workspaceQueryKey(workspaceId, "automation", "switch"),
    queryFn: () => workspaceAutomations.getSwitch(workspaceId),
    enabled: Boolean(workspaceId),
    staleTime: 0,
    retry: false,
  });
  const refresh = useCallback(
    () =>
      queryClient.invalidateQueries({
        queryKey: workspaceQueryKey(workspaceId, "automation"),
      }),
    [queryClient, workspaceId],
  );

  const createMutation = useMutation({
    mutationFn: (input: CreateWorkspaceWebhookRuleInput) =>
      workspaceAutomations.createWebhookRule(workspaceId, input),
  });
  const createSlackMutation = useMutation({
    mutationFn: (input: CreateWorkspaceSlackRuleInput) =>
      workspaceAutomations.createSlackRule(workspaceId, input),
  });
  const enabledMutation = useMutation({
    mutationFn: (input: { rule: WorkspaceWideRuleDto; enabled: boolean }) =>
      workspaceAutomations.setEnabled(
        workspaceId,
        null,
        input.rule.id,
        input.enabled,
        input.rule.version,
      ),
  });
  const switchMutation = useMutation({
    mutationFn: (input: { paused: boolean; version: number }) =>
      workspaceAutomations.setSwitch(workspaceId, input.paused, input.version),
  });
  const cancelMutation = useMutation({
    mutationFn: (input: { ruleId: string; runId: string }) =>
      workspaceAutomations.cancelRun(
        workspaceId,
        null,
        input.ruleId,
        input.runId,
      ),
  });
  const rerunMutation = useMutation({
    mutationFn: (input: { ruleId: string; runId: string; stepIndex: number }) =>
      workspaceAutomations.rerunStep(
        workspaceId,
        null,
        input.ruleId,
        input.runId,
        input.stepIndex,
      ),
  });

  const createWebhookRule = useCallback(
    async (
      input: CreateWorkspaceWebhookRuleInput,
    ): Promise<WorkspaceAutomationWriteResult> => {
      try {
        await createMutation.mutateAsync(input);
        await refresh();
        return { ok: true };
      } catch (error) {
        return automationWriteFailure(error);
      }
    },
    [createMutation, refresh],
  );
  const createSlackRule = useCallback(
    async (
      input: CreateWorkspaceSlackRuleInput,
    ): Promise<WorkspaceAutomationWriteResult> => {
      try {
        await createSlackMutation.mutateAsync(input);
        await refresh();
        return { ok: true };
      } catch (error) {
        const result = automationWriteFailure(error);
        // A connection the server refused may have changed since the list was read: read it again.
        if (!result.ok && result.invalidArea?.startsWith("slack-"))
          await slackConnections.refetch();
        return result;
      }
    },
    [createSlackMutation, refresh, slackConnections],
  );
  const setEnabled = useCallback(
    async (
      rule: WorkspaceWideRuleDto,
      enabled: boolean,
    ): Promise<WorkspaceAutomationWriteResult> => {
      try {
        await enabledMutation.mutateAsync({ rule, enabled });
        await refresh();
        return { ok: true };
      } catch (error) {
        const result = automationWriteFailure(error);
        // Someone changed the rule first: show their version instead of ours.
        if (!result.ok && result.reason === "conflict") await refresh();
        return result;
      }
    },
    [enabledMutation, refresh],
  );
  /** Pauses or resumes all automation with the switch version this page read; a stale one reads the switch again. */
  const setPaused = useCallback(
    async (paused: boolean): Promise<WorkspaceAutomationWriteResult> => {
      try {
        await switchMutation.mutateAsync({
          paused,
          version: automationSwitch.data?.version ?? 0,
        });
        await refresh();
        return { ok: true };
      } catch (error) {
        const result = automationWriteFailure(error);
        await refresh();
        return result;
      }
    },
    [switchMutation, automationSwitch.data, refresh],
  );
  const cancelRun = useCallback(
    async (
      ruleId: string,
      runId: string,
    ): Promise<WorkspaceAutomationWriteResult> => {
      try {
        await cancelMutation.mutateAsync({ ruleId, runId });
        await refresh();
        return { ok: true };
      } catch (error) {
        const result = cancelFailure(error);
        if (result.reason === "not-queued" || result.reason === "not-found")
          await refresh();
        return result;
      }
    },
    [cancelMutation, refresh],
  );
  const rerunStep = useCallback(
    async (
      ruleId: string,
      runId: string,
      stepIndex: number,
    ): Promise<WorkspaceAutomationWriteResult> => {
      try {
        await rerunMutation.mutateAsync({ ruleId, runId, stepIndex });
        await refresh();
        return { ok: true };
      } catch (error) {
        const result = rerunFailure(error);
        await refresh();
        return result;
      }
    },
    [rerunMutation, refresh],
  );

  const forbidden = isForbidden(rules.error);
  return {
    rules: rules.data ?? [],
    isLoading: rules.isLoading,
    isError: rules.isError && !forbidden,
    forbidden,
    refetch: refresh,
    createWebhookRule,
    createSlackRule,
    slackConnections: {
      status: slackConnections.isError
        ? ("error" as const)
        : slackConnections.isLoading
          ? ("loading" as const)
          : ("ready" as const),
      data: slackConnections.data ?? [],
    },
    setEnabled,
    automationSwitch: {
      status: automationSwitch.isError
        ? ("error" as const)
        : automationSwitch.isLoading
          ? ("loading" as const)
          : ("ready" as const),
      paused: automationSwitch.data?.paused === true,
      pausedAt: automationSwitch.data?.pausedAt ?? null,
    },
    setPaused,
    cancelRun,
    rerunStep,
    openRuleId,
    openRuns: setOpenRuleId,
    reloadRuns: () => void runs.refetch(),
    runs: {
      status: runs.isError
        ? ("error" as const)
        : runs.isLoading
          ? ("loading" as const)
          : ("ready" as const),
      data: runs.data ?? [],
    },
  };
}
