import { useCallback, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { workspaceQueryKey } from "@notrelix/query";
import type {
  CreateWorkspaceAutomationInput,
  WorkspaceAutomationCheckResult,
  WorkspaceAutomationTestResult,
  WorkspaceAutomationDefinition,
  WorkspaceAutomationWriteResult,
  WorkspaceRuleInvalidArea,
} from "@notrelix/work-management-core";
import { useWorkManagementServices } from "../services";

const rulesKey = (workspaceId: string, boardId: string) =>
  workspaceQueryKey(workspaceId, "automation", "rules", boardId);
const runsKey = (workspaceId: string, ruleId: string) =>
  workspaceQueryKey(workspaceId, "automation", "runs", ruleId);
const deletedKey = (workspaceId: string, boardId: string) =>
  workspaceQueryKey(workspaceId, "automation", "deleted", boardId);

function errorKind(error: unknown): string | null {
  return typeof error === "object" &&
    error !== null &&
    "kind" in error &&
    typeof error.kind === "string"
    ? error.kind
    : null;
}

function brokenReferencesOf(
  error: unknown,
): { kind: string; id: string; field: string }[] {
  const details = (error as { details?: unknown } | null)?.details;
  const rows = (details as { brokenReferences?: unknown } | null)
    ?.brokenReferences;
  if (!Array.isArray(rows)) return [];
  return rows.flatMap((row: unknown) => {
    const { kind, id, field } = (row ?? {}) as Record<string, unknown>;
    return typeof kind === "string" &&
      typeof id === "string" &&
      typeof field === "string"
      ? [{ kind, id, field }]
      : [];
  });
}

/** The stable code of the plan limit Billing refuses an enable with. */
const PLAN_LIMIT_CODE = "Billing_Usage_FeatureLimitExceeded";

/** The four ways a Slack action's connection is refused at save, each told beside the connection. */
const SLACK_REFUSALS: Readonly<Record<string, WorkspaceRuleInvalidArea>> = {
  Automation_Action_SlackConnectionNotFound: "slack-not-found",
  Automation_Action_SlackConnectionNotActive: "slack-not-active",
  Automation_Action_SlackConnectionExpired: "slack-expired",
  Automation_Action_SlackConnectionNotGranted: "slack-not-granted",
};

/** Which part of the rule form a rejected write belongs to, from the server's property names or its rule code. */
function invalidAreaOf(error: unknown): WorkspaceRuleInvalidArea | undefined {
  const code = String((error as { ruleCode?: unknown } | null)?.ruleCode ?? "");
  if (code === "Automation_Configuration_SecretFieldNotAllowed")
    return "secret";
  if (code === "Automation_Trigger_NotRunnable") return "trigger-unavailable";
  if (code === "Automation_Action_NotRunnable") return "action-unavailable";
  const slack = SLACK_REFUSALS[code];
  if (slack) return slack;
  if (code === "Automation_ActionValidator_InvalidSlackMessageJson")
    return "slack-message";
  if (code === "Automation_Rule_NameCannotBeEmpty") return "name";
  if (code === "Automation_Rule_MustHaveTrigger") return "trigger";
  if (code === "Automation_TriggerValidator_InvalidScheduleTriggerJson")
    return "trigger";
  if (
    code.startsWith("Automation_Action_") ||
    code === "Automation_Rule_MustHaveAction"
  )
    return "actions";
  if (code.startsWith("Automation_Condition_")) return "conditions";
  const errors = (error as { validationErrors?: unknown } | null)
    ?.validationErrors;
  const keys =
    errors && typeof errors === "object"
      ? Object.keys(errors).map((key) => key.toLowerCase())
      : [];
  if (keys.some((key) => key === "name")) return "name";
  if (keys.some((key) => key.startsWith("trigger"))) return "trigger";
  if (keys.some((key) => key.startsWith("condition"))) return "conditions";
  if (keys.some((key) => key.startsWith("action") || key === "configuration"))
    return "actions";
  return undefined;
}

export function automationWriteFailure(
  error: unknown,
): WorkspaceAutomationWriteResult {
  const kind = errorKind(error);
  // UC-AUT-D10 / K04: an enable refused because a target the rule names is archived or deleted.
  if (
    (error as { ruleCode?: unknown } | null)?.ruleCode ===
    "Automation_Rule_BrokenReference"
  ) {
    return {
      ok: false,
      reason: "broken-reference",
      brokenReferences: brokenReferencesOf(error),
    };
  }
  // UC-AUT-M01: Billing refused the slot by its stable code, whatever status carried it.
  if ((error as { ruleCode?: unknown } | null)?.ruleCode === PLAN_LIMIT_CODE)
    return { ok: false, reason: "limit" };
  if (kind === "forbidden") return { ok: false, reason: "forbidden" };
  // UC-AUT-A04: the rule changed since the editor read it (412), nothing was saved.
  if (kind === "conflict") return { ok: false, reason: "conflict" };
  if (kind === "validation") {
    // UC-AUT-A03: the workspace holds the most rules the platform allows.
    if (
      (error as { ruleCode?: unknown } | null)?.ruleCode ===
      "Automation_Rule_TooManyRules"
    )
      return { ok: false, reason: "too-many" };
    // The message is only a fallback for a limit that carried no code.
    const text = String((error as { message?: unknown }).message ?? "");
    if (/limit/i.test(text)) return { ok: false, reason: "limit" };
    // UC-AUT-K02: a rejection the server tied to one part of the form is told there.
    const invalidArea = invalidAreaOf(error);
    return {
      ok: false,
      reason: "invalid",
      ...(invalidArea ? { invalidArea } : {}),
    };
  }
  return { ok: false, reason: "failed" };
}

/** A refused rerun: the page says which refusal it was, by the server's stable code. */
export function rerunFailure(
  error: unknown,
): Extract<WorkspaceAutomationWriteResult, { ok: false }> {
  const code = (error as { ruleCode?: unknown } | null)?.ruleCode;
  switch (code) {
    case "Automation_Rerun_RuleNotActive":
      return { ok: false, reason: "rerun-rule-off" };
    case "Automation_Rerun_RuleInvalid":
      return { ok: false, reason: "rerun-rule-invalid" };
    case "Automation_Rerun_LimitReached":
      return { ok: false, reason: "rerun-limit" };
    case "Automation_Rerun_InProgress":
      return { ok: false, reason: "rerun-in-progress" };
    case "Automation_Rerun_NotRerunnable":
      return { ok: false, reason: "rerun-not-rerunnable" };
  }
  switch (errorKind(error)) {
    case "forbidden":
      return { ok: false, reason: "forbidden" };
    case "not_found":
      return { ok: false, reason: "not-found" };
    default:
      return { ok: false, reason: "failed" };
  }
}

/** A refused cancel: the page says which refusal it was (403, 404 or 409). */
export function cancelFailure(
  error: unknown,
): Extract<WorkspaceAutomationWriteResult, { ok: false }> {
  switch (errorKind(error)) {
    case "forbidden":
      return { ok: false, reason: "cancel-forbidden" };
    case "not_found":
      return { ok: false, reason: "not-found" };
    case "conflict":
      return { ok: false, reason: "not-queued" };
    default:
      return { ok: false, reason: "failed" };
  }
}

/**
 * The rules of the workspace, their writes and the runs of the rule that is
 * open. Only a person who manages the workspace reads them (`forbidden`).
 */
export function useWorkspaceAutomations(
  workspaceId: string,
  boardId: string,
  allowed = true,
) {
  const { workspaceAutomations } = useWorkManagementServices();
  const queryClient = useQueryClient();
  const [openRuleId, setOpenRuleId] = useState<string | null>(null);
  const [deletedOpen, setDeletedOpen] = useState(false);

  const rules = useQuery({
    queryKey: rulesKey(workspaceId, boardId),
    queryFn: () => workspaceAutomations.list(workspaceId, boardId),
    enabled: Boolean(workspaceId && boardId && allowed),
    staleTime: 0,
    retry: false,
  });
  const teams = useQuery({
    queryKey: workspaceQueryKey(workspaceId, "automation", "teams"),
    queryFn: () => workspaceAutomations.listTeams(workspaceId),
    enabled: Boolean(workspaceId && allowed),
    staleTime: 60_000,
    retry: false,
  });
  const runs = useQuery({
    queryKey: runsKey(workspaceId, openRuleId ?? "-"),
    queryFn: () => workspaceAutomations.runs(boardId, openRuleId!),
    enabled: Boolean(workspaceId && openRuleId),
    staleTime: 0,
    retry: false,
  });

  const deleted = useQuery({
    queryKey: deletedKey(workspaceId, boardId),
    queryFn: () => workspaceAutomations.listDeleted(workspaceId, boardId),
    enabled: Boolean(workspaceId && boardId && allowed && deletedOpen),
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
    mutationFn: (input: CreateWorkspaceAutomationInput) =>
      workspaceAutomations.create(workspaceId, input),
  });
  const enabledMutation = useMutation({
    mutationFn: (input: {
      ruleId: string;
      enabled: boolean;
      expectedVersion: number;
    }) =>
      workspaceAutomations.setEnabled(
        workspaceId,
        boardId,
        input.ruleId,
        input.enabled,
        input.expectedVersion,
      ),
  });
  const updateMutation = useMutation({
    mutationFn: (input: {
      ruleId: string;
      definition: WorkspaceAutomationDefinition;
      expectedVersion: number;
    }) =>
      workspaceAutomations.update(
        workspaceId,
        boardId,
        input.ruleId,
        input.definition,
        input.expectedVersion,
      ),
  });
  const restoreMutation = useMutation({
    mutationFn: (ruleId: string) =>
      workspaceAutomations.restore(workspaceId, boardId, ruleId),
  });
  const removeMutation = useMutation({
    mutationFn: (ruleId: string) =>
      workspaceAutomations.remove(workspaceId, boardId, ruleId),
  });
  const runnerMutation = useMutation({
    mutationFn: (input: {
      ruleId: string;
      runnerUserId: string;
      expectedVersion: number;
    }) =>
      workspaceAutomations.setRunner(
        workspaceId,
        boardId,
        input.ruleId,
        input.runnerUserId,
        input.expectedVersion,
      ),
  });
  const cancelMutation = useMutation({
    mutationFn: (input: { ruleId: string; runId: string }) =>
      workspaceAutomations.cancelRun(
        workspaceId,
        boardId,
        input.ruleId,
        input.runId,
      ),
  });

  const rerunMutation = useMutation({
    mutationFn: (input: { ruleId: string; runId: string; stepIndex: number }) =>
      workspaceAutomations.rerunStep(
        workspaceId,
        boardId,
        input.ruleId,
        input.runId,
        input.stepIndex,
      ),
  });

  const create = useCallback(
    async (
      input: CreateWorkspaceAutomationInput,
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
  const setEnabled = useCallback(
    async (
      ruleId: string,
      enabled: boolean,
    ): Promise<WorkspaceAutomationWriteResult> => {
      // The version of the rule this screen shows; a rule edited elsewhere since is refused.
      const expectedVersion =
        rules.data?.find((rule) => rule.id === ruleId)?.version ?? 1;
      try {
        await enabledMutation.mutateAsync({ ruleId, enabled, expectedVersion });
        await refresh();
        return { ok: true };
      } catch (error) {
        // UC-AUT-E01/E02: the rule changed under the screen; show the truth and say so.
        if (errorKind(error) === "conflict") {
          await refresh();
          return { ok: false, reason: "conflict" };
        }
        return automationWriteFailure(error);
      }
    },
    [enabledMutation, refresh, rules.data],
  );

  const update = useCallback(
    async (
      ruleId: string,
      definition: WorkspaceAutomationDefinition,
      expectedVersion: number,
    ): Promise<WorkspaceAutomationWriteResult> => {
      try {
        await updateMutation.mutateAsync({
          ruleId,
          definition,
          expectedVersion,
        });
        await refresh();
        return { ok: true };
      } catch (error) {
        const result = automationWriteFailure(error);
        // Someone saved first: re-read the list so the page shows their version.
        if (!result.ok && result.reason === "conflict") await refresh();
        return result;
      }
    },
    [updateMutation, refresh],
  );
  const remove = useCallback(
    async (ruleId: string): Promise<WorkspaceAutomationWriteResult> => {
      try {
        await removeMutation.mutateAsync(ruleId);
        setOpenRuleId((open) => (open === ruleId ? null : open));
        await refresh();
        return { ok: true };
      } catch (error) {
        return automationWriteFailure(error);
      }
    },
    [removeMutation, refresh],
  );

  const restore = useCallback(
    async (ruleId: string): Promise<WorkspaceAutomationWriteResult> => {
      try {
        await restoreMutation.mutateAsync(ruleId);
        await refresh();
        return { ok: true };
      } catch (error) {
        if (errorKind(error) === "not_found") {
          await refresh();
          return { ok: false, reason: "restore-gone" };
        }
        return automationWriteFailure(error);
      }
    },
    [restoreMutation, refresh],
  );

  const setRunner = useCallback(
    async (
      ruleId: string,
      runnerUserId: string,
    ): Promise<WorkspaceAutomationWriteResult> => {
      // The version of the rule this screen shows; a rule edited elsewhere since is refused.
      const expectedVersion =
        rules.data?.find((rule) => rule.id === ruleId)?.version ?? 1;
      try {
        await runnerMutation.mutateAsync({
          ruleId,
          runnerUserId,
          expectedVersion,
        });
        await refresh();
        return { ok: true };
      } catch (error) {
        const kind = errorKind(error);
        // UC-AUT-E04: the rule changed under the screen (show the truth), or the person cannot run it.
        if (kind === "conflict") {
          await refresh();
          return { ok: false, reason: "conflict" };
        }
        if (kind === "forbidden")
          return { ok: false, reason: "runner-refused" };
        if (kind === "not_found") {
          await refresh();
          return { ok: false, reason: "not-found" };
        }
        return automationWriteFailure(error);
      }
    },
    [runnerMutation, refresh, rules.data],
  );

  /** UC-AUT-E07: reads what would refuse turning the rule on; it changes nothing. */
  const check = useCallback(
    async (ruleId: string): Promise<WorkspaceAutomationCheckResult> => {
      try {
        return {
          ok: true,
          items: await workspaceAutomations.check(workspaceId, boardId, ruleId),
        };
      } catch (error) {
        const kind = errorKind(error);
        if (kind === "forbidden") return { ok: false, reason: "forbidden" };
        if (kind === "not_found") return { ok: false, reason: "not-found" };
        return { ok: false, reason: "failed" };
      }
    },
    [workspaceAutomations, workspaceId, boardId],
  );

  /** UC-AUT-G06: a dry run of the rule for a sample item; it changes nothing. */
  const testRun = useCallback(
    async (
      ruleId: string,
      itemId: string | null,
    ): Promise<WorkspaceAutomationTestResult> => {
      try {
        return {
          ok: true,
          ...(await workspaceAutomations.testRun(
            workspaceId,
            boardId,
            ruleId,
            itemId,
          )),
        };
      } catch (error) {
        if (
          (error as { ruleCode?: unknown } | null)?.ruleCode ===
          "Automation_Test_ItemRequired"
        )
          return { ok: false, reason: "item-required" };
        const kind = errorKind(error);
        if (kind === "forbidden") return { ok: false, reason: "forbidden" };
        if (kind === "not_found") return { ok: false, reason: "not-found" };
        return { ok: false, reason: "failed" };
      }
    },
    [workspaceAutomations, workspaceId, boardId],
  );

  const cancelRun = useCallback(
    async (
      ruleId: string,
      runId: string,
    ): Promise<WorkspaceAutomationWriteResult> => {
      try {
        await cancelMutation.mutateAsync({ ruleId, runId });
        // Refreshing the automation keys also re-reads the open rule's runs.
        await refresh();
        return { ok: true };
      } catch (error) {
        const result = cancelFailure(error);
        // The run changed or vanished under the page: re-read the list so it shows the truth.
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
        // The new run joins the open rule's history.
        await refresh();
        return { ok: true };
      } catch (error) {
        const result = rerunFailure(error);
        // The run or the rule changed under the page: re-read so it shows the truth.
        await refresh();
        return result;
      }
    },
    [rerunMutation, refresh],
  );

  const forbidden = errorKind(rules.error) === "forbidden";
  return {
    teams: teams.data ?? [],
    rules: rules.data ?? [],
    isLoading: rules.isLoading,
    isError: rules.isError && !forbidden,
    forbidden,
    refetch: refresh,
    create,
    update,
    remove,
    setEnabled,
    setRunner,
    check,
    testRun,
    cancelRun,
    rerunStep,
    restore,
    deleted: {
      status: deleted.isError
        ? ("error" as const)
        : deleted.isLoading
          ? ("loading" as const)
          : ("ready" as const),
      data: deleted.data ?? [],
    },
    onOpenDeleted: setDeletedOpen,
    openRuleId,
    openRuns: setOpenRuleId,
    reloadRuns: () => void runs.refetch(),
    runs: runs.data ?? [],
    runsLoading: runs.isLoading && Boolean(openRuleId),
    runsError: runs.isError,
  };
}
