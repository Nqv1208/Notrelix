import { useMemo, useState } from "react";
import { useSearch } from "@tanstack/react-router";
import { assignFailureOf } from "@notrelix/features-governance/core";
import {
  createUseAccessExplanation,
  createUseWorkspaceCustomRoles,
} from "@notrelix/features-governance/web";
import {
  describeWorkspaceFailure,
  isWorkspaceAdmin,
} from "@notrelix/features-workspace/core";
import {
  createUseWorkspaceMembers,
  MemberAccessCheck,
  useWorkspaceMembersCopy,
  useWorkspaceTeamsCopy,
  WorkspaceSetupFrame,
  type AccessCheckQuestion,
  type AccessCheckState,
} from "@notrelix/features-workspace/web";
import { useAppRuntime } from "@notrelix/runtime-web";
import { useWorkspaceBoards } from "@notrelix/work-management-state";
import { useWorkspaceContext } from "@/providers/workspace-provider";
import { useSetupFrame } from "@/shell/workspace/use-setup-frame";
import { useWorkspaceViewer } from "@/shell/workspace/use-workspace-viewer";
import { usePermissionWords } from "./admin-roles";

const BOARD_KIND = "work-management.board";

/**
 * "Access check" of the workspace setup: why one person can or cannot do one action here, from the server's
 * own decision. Open to the workspace Owner and Admin, who are the ones allowed to read the audit trail.
 */
export function AccessCheckPage() {
  const { workspaceId, workspace } = useWorkspaceContext();
  const search = useSearch({ strict: false }) as { userId?: string };
  const teamsCopy = useWorkspaceTeamsCopy();
  const copy = useWorkspaceMembersCopy();
  const frame = useSetupFrame("access");
  const viewer = useWorkspaceViewer(workspaceId);
  const admin = isWorkspaceAdmin(viewer.role);
  const words = usePermissionWords();
  const { api: runtimeClient } = useAppRuntime();
  const hooks = useMemo(() => {
    const deps = {
      api: runtimeClient.api,
      endpoints: {
        workspaceRoles: runtimeClient.endpoints.workspaces.roles,
        memberCustomRole: runtimeClient.endpoints.workspaces.memberCustomRole,
        permissionCatalog: runtimeClient.endpoints.accounts.permissionCatalog,
        accessExplanations:
          runtimeClient.endpoints.workspaces.accessExplanations,
      },
    };
    return {
      useMembers: createUseWorkspaceMembers({ api: runtimeClient.api }),
      useRoles: createUseWorkspaceCustomRoles(deps),
      useExplain: createUseAccessExplanation(deps),
    };
  }, [runtimeClient]);
  const members = hooks.useMembers(workspaceId, { enabled: admin });
  const roles = hooks.useRoles(workspaceId, admin);
  const boards = useWorkspaceBoards(workspaceId);
  const explain = hooks.useExplain(workspaceId);
  const [state, setState] = useState<AccessCheckState>({ kind: "idle" });

  const people = useMemo(() => {
    const customOf = new Map<string, string>();
    for (const role of roles.roles ?? [])
      for (const userId of role.holderIds) customOf.set(userId, role.name);
    return (members.data ?? [])
      .filter((member) => member.membership !== "suspended")
      .map((member) => ({
        userId: member.userId,
        name: member.name,
        roleLabel: customOf.get(member.userId) ?? copy.roles[member.role],
      }));
  }, [members.data, roles.roles, copy]);

  const actions = useMemo(
    () =>
      (roles.catalog ?? [])
        .map((row) => ({ value: row.action, label: words.action(row.action) }))
        .sort((a, b) => a.label.localeCompare(b.label)),
    [roles.catalog, words],
  );

  const boardOptions = useMemo(
    () =>
      (boards.data ?? []).map((board) => ({
        value: board.id,
        label: board.title,
      })),
    [boards.data],
  );

  const onCheck = (question: AccessCheckQuestion) => {
    setState({ kind: "pending" });
    explain.mutate(
      {
        userId: question.userId,
        action: question.action,
        resource: question.boardId
          ? { kind: BOARD_KIND, id: question.boardId }
          : null,
      },
      {
        onSuccess: (explanation) =>
          setState({ kind: "done", question, explanation }),
        onError: (error) =>
          setState({
            kind: "failed",
            gone: assignFailureOf(error) === "gone",
            forbidden: describeWorkspaceFailure(error).kind === "forbidden",
          }),
      },
    );
  };

  return (
    <WorkspaceSetupFrame
      copy={teamsCopy}
      frame={frame}
      title={copy.customRoles.access.title}
    >
      <div className="mx-auto w-full max-w-4xl px-6 py-6 max-md:px-4">
        <MemberAccessCheck
          copy={copy}
          workspaceName={workspace?.name ?? ""}
          people={people}
          actions={actions}
          boards={boardOptions}
          initialUserId={search.userId ?? null}
          // The role is known and is not Owner or Admin: the server would refuse every check, so say so at once.
          state={
            viewer.role !== null && !admin
              ? { kind: "failed", gone: false, forbidden: true }
              : state
          }
          onCheck={onCheck}
        />
      </div>
    </WorkspaceSetupFrame>
  );
}
