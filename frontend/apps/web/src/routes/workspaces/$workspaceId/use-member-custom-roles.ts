import { useMemo } from "react";
import { toast } from "sonner";
import {
  assignFailureOf,
  grantChange,
  type AssignFailure,
  type BuiltInRole,
  type WorkspaceCustomRole,
} from "@notrelix/features-governance/core";
import {
  createUseCustomRoleChange,
  createUseWorkspaceCustomRoles,
} from "@notrelix/features-governance/web";
import type {
  WorkspaceMember,
  WorkspaceRole,
} from "@notrelix/features-workspace/core";
import {
  formatCopy,
  type CustomRoleChoice,
  type MemberCustomRoles,
  type RoleTarget,
  type WorkspaceMembersCopy,
} from "@notrelix/features-workspace/web";
import { useAppRuntime } from "@notrelix/runtime-web";
import { usePermissionWords } from "./admin-roles";

const BUILT_IN: Record<WorkspaceRole, BuiltInRole> = {
  owner: "Owner",
  admin: "Admin",
  member: "Member",
  guest: "Guest",
};

const WORKSPACE_ROLE: Record<BuiltInRole, WorkspaceRole> = {
  Owner: "owner",
  Admin: "admin",
  Member: "member",
  Guest: "guest",
};

function choiceOf(role: WorkspaceCustomRole): CustomRoleChoice {
  const diff = [
    role.addedActions.length > 0 ? `+${role.addedActions.length}` : "",
    role.removedActions.length > 0 ? `−${role.removedActions.length}` : "",
  ]
    .filter(Boolean)
    .join(" ");
  return {
    id: role.id,
    name: role.name,
    base: WORKSPACE_ROLE[role.baseRole],
    here: role.holderIds.length,
    diff,
  };
}

/**
 * Custom roles on the Members page: the menu's choices, who holds which, and the change itself. Only
 * workspace admins read the list; for anyone else the page shows built-in roles only.
 */
export function useMemberCustomRoles({
  workspaceId,
  enabled,
  copy,
  manageHref,
  changeBuiltInRole,
}: {
  workspaceId: string;
  enabled: boolean;
  copy: WorkspaceMembersCopy;
  manageHref: string | null;
  /** Sets the member's built-in role after the custom one is taken off. */
  changeBuiltInRole: (
    member: WorkspaceMember,
    role: WorkspaceRole,
  ) => Promise<unknown>;
}): MemberCustomRoles | null {
  const { api: runtimeClient } = useAppRuntime();
  const hooks = useMemo(() => {
    const deps = {
      api: runtimeClient.api,
      endpoints: {
        workspaceRoles: runtimeClient.endpoints.workspaces.roles,
        memberCustomRole: runtimeClient.endpoints.workspaces.memberCustomRole,
        permissionCatalog: runtimeClient.endpoints.accounts.permissionCatalog,
      },
    };
    return {
      useRoles: createUseWorkspaceCustomRoles(deps),
      useChange: createUseCustomRoleChange(deps),
    };
  }, [runtimeClient]);
  const list = hooks.useRoles(workspaceId, enabled);
  const change = hooks.useChange(workspaceId);
  const words = usePermissionWords();

  return useMemo<MemberCustomRoles | null>(() => {
    const { roles, catalog } = list;
    if (!enabled || !roles || !catalog) return null;
    const byId = new Map(roles.map((r) => [r.id, r]));
    const held = new Map<string, CustomRoleChoice>();
    for (const role of roles)
      for (const userId of role.holderIds) held.set(userId, choiceOf(role));
    const grantOf = (
      member: WorkspaceMember,
      target: RoleTarget | null,
    ): WorkspaceCustomRole | BuiltInRole => {
      if (!target) {
        const id = held.get(member.userId)?.id;
        return (id && byId.get(id)) || BUILT_IN[member.role];
      }
      return target.kind === "custom"
        ? (byId.get(target.role.id) ?? BUILT_IN[member.role])
        : BUILT_IN[target.role];
    };

    return {
      choices: roles.filter((r) => r.status === "Active").map(choiceOf),
      frozen: !list.enabled,
      held,
      manageHref,
      describe: (member, target) => {
        const { gained, lost } = grantChange(
          catalog,
          grantOf(member, null),
          grantOf(member, target),
        );
        return {
          gained: gained.map(words.action),
          lost: lost.map(words.action),
        };
      },
      assignMany: async (members, role) => {
        const outcomes = new Map<string, AssignFailure | null>();
        // One write per person, in order: a refusal for one never stops or undoes the others.
        for (const member of members) {
          try {
            await change.mutateAsync({
              userId: member.userId,
              roleId: role.id,
            });
            outcomes.set(member.userId, null);
          } catch (error) {
            outcomes.set(member.userId, assignFailureOf(error));
          }
        }
        return outcomes;
      },
      onChange: async (member, target) => {
        try {
          if (target.kind === "custom") {
            await change.mutateAsync({
              userId: member.userId,
              roleId: target.role.id,
            });
          } else {
            await change.mutateAsync({ userId: member.userId, roleId: null });
            if (target.role !== member.role)
              await changeBuiltInRole(member, target.role);
          }
        } catch (error) {
          return assignFailureOf(error);
        }
        toast.success(
          formatCopy(copy.toasts.roleChanged, {
            name: member.name,
            role:
              target.kind === "custom"
                ? target.role.name
                : copy.roles[target.role],
          }),
        );
        return null;
      },
    };
  }, [list, enabled, manageHref, words, change, changeBuiltInRole, copy]);
}
