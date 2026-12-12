import { useCallback, useMemo, useState } from "react";
import { useNavigate } from "@tanstack/react-router";
import {
  createUseWorkspaceSettings,
  createUseWorkspaceSettingsMutations,
  useWorkspaceTeamsCopy,
  useWorkspaceTokenPolicyCopy,
  WorkspaceTokenPolicySurface,
  type TokenPolicyFailure,
} from "@notrelix/features-workspace/web";
import { describeWorkspaceFailure } from "@notrelix/features-workspace/core";
import { useAppRuntime } from "@notrelix/runtime-web";
import { useWorkspaceContext } from "@/providers/workspace-provider";
import { useSetupFrame } from "@/shell/workspace/use-setup-frame";
import { useWorkspaceViewer } from "@/shell/workspace/use-workspace-viewer";

/**
 * API tokens of the workspace (UC-GOV-H08): the Owner's cap on the life of a new token. The Owner changes it; an
 * Admin sees it read-only with the reason. The producer authorizes the write: a 403 is drawn, never hidden.
 */
export function TokenPolicyPage() {
  const { workspaceId, workspace, refetch } = useWorkspaceContext();
  const teamsCopy = useWorkspaceTeamsCopy();
  const copy = useWorkspaceTokenPolicyCopy();
  const frame = useSetupFrame("tokens");
  const navigate = useNavigate();
  const { api: runtimeClient } = useAppRuntime();
  const hooks = useMemo(() => {
    const deps = { api: runtimeClient.api, endpoints: runtimeClient.endpoints };
    return {
      useSettings: createUseWorkspaceSettings(deps),
      useMutations: createUseWorkspaceSettingsMutations(deps),
    };
  }, [runtimeClient]);
  const viewer = useWorkspaceViewer(workspaceId);
  const settings = hooks.useSettings(workspaceId);
  const mutations = hooks.useMutations(workspaceId);
  const [failure, setFailure] = useState<TokenPolicyFailure>(null);
  const [saved, setSaved] = useState(false);

  const onChange = useCallback(
    (capDays: number | null) => {
      const version = workspace?.version;
      if (version === undefined) return;
      setFailure(null);
      setSaved(false);
      mutations.updateApiTokenPolicy.mutate(
        { maxLifetimeDays: capDays, expectedVersion: version },
        {
          onSuccess: () => {
            setSaved(true);
            void refetch();
          },
          onError: (error) => {
            const kind = describeWorkspaceFailure(error).kind;
            setFailure(
              kind === "conflict"
                ? "conflict"
                : kind === "forbidden"
                  ? "forbidden"
                  : "failed",
            );
          },
        },
      );
    },
    [mutations.updateApiTokenPolicy, refetch, workspace?.version],
  );

  return (
    <WorkspaceTokenPolicySurface
      copy={copy}
      teamsCopy={teamsCopy}
      frame={frame}
      state={
        settings.isError
          ? { status: "error" }
          : !settings.data
            ? { status: "loading" }
            : {
                status: "ready",
                data: {
                  capDays: settings.data.apiTokenMaxLifetimeDays ?? null,
                },
              }
      }
      canManage={viewer.role === "owner"}
      saving={mutations.updateApiTokenPolicy.isPending}
      saved={saved}
      failure={failure}
      tokensLink={{
        href: `/workspaces/${encodeURIComponent(workspaceId)}/account/tokens`,
        onNavigate: () =>
          void navigate({
            to: "/workspaces/$workspaceId/account/tokens",
            params: { workspaceId },
          } as never),
      }}
      onChange={onChange}
      onRetry={() => void settings.refetch()}
    />
  );
}
