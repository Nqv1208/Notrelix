import { useCallback } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { workspaceQueryKey } from "@notrelix/query";
import type { ManualAutomationRunResult } from "@notrelix/work-management-core";
import { useWorkManagementServices } from "../services";

const manualKey = (workspaceId: string, boardId: string, itemId: string) =>
  workspaceQueryKey(workspaceId, "automation", "manual", boardId, itemId);

/** A refused press on Run: which refusal it was, by the server's stable code, else by the kind of error. */
export function manualRunFailure(
  error: unknown,
): Extract<ManualAutomationRunResult, { ok: false }> {
  const code = (error as { ruleCode?: unknown } | null)?.ruleCode;
  if (code === "Automation_Manual_RuleNotActive")
    return { ok: false, reason: "rule-off" };
  if (code === "Automation_Manual_NotManual")
    return { ok: false, reason: "not-manual" };
  if (code === "Automation_Manual_NotStarted")
    return { ok: false, reason: "not-started" };
  const kind = (error as { kind?: unknown } | null)?.kind;
  if (kind === "forbidden") return { ok: false, reason: "forbidden" };
  if (kind === "not_found") return { ok: false, reason: "not-found" };
  return { ok: false, reason: "failed" };
}

/**
 * The manual rules of an item's board and the press that runs one on the item (anyone who can edit the item). The list is
 * read when the Run menu opens (`enabled`); nothing is read for a card that cannot be edited.
 */
export function useManualAutomations(
  workspaceId: string,
  boardId: string,
  itemId: string,
  enabled: boolean,
) {
  const { workspaceAutomations } = useWorkManagementServices();
  const queryClient = useQueryClient();
  const key = manualKey(workspaceId, boardId, itemId);

  const rules = useQuery({
    queryKey: key,
    queryFn: () =>
      workspaceAutomations.listManual(workspaceId, boardId, itemId),
    enabled: Boolean(workspaceId && boardId && itemId && enabled),
    staleTime: 0,
    retry: false,
  });
  const runMutation = useMutation({
    mutationFn: (ruleId: string) =>
      workspaceAutomations.runManual(workspaceId, ruleId, itemId),
  });

  const run = useCallback(
    async (ruleId: string): Promise<ManualAutomationRunResult> => {
      try {
        const result = await runMutation.mutateAsync(ruleId);
        void queryClient.invalidateQueries({
          queryKey: workspaceQueryKey(
            workspaceId,
            "automation",
            "runs",
            ruleId,
          ),
        });
        return { ok: true, run: result };
      } catch (error) {
        const failure = manualRunFailure(error);
        // The rule changed since the list was read: read it again so the menu tells the truth.
        if (failure.reason === "rule-off" || failure.reason === "not-found")
          void queryClient.invalidateQueries({ queryKey: key });
        return failure;
      }
    },
    [runMutation, queryClient, workspaceId, key],
  );

  return {
    rules: rules.data ?? [],
    isLoading: rules.isLoading,
    isError: rules.isError,
    isRunning: runMutation.isPending,
    run,
  };
}
