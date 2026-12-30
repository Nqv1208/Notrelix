import { useCallback, useMemo, useState } from "react";
import { useNavigate, useSearch } from "@tanstack/react-router";
import { toast } from "sonner";
import {
  isWorkspaceAdmin,
  pendingInvitationFor,
  type CreateWorkspaceInvitationInput,
  type WorkspaceFailure,
  type WorkspaceInvitation,
  type WorkspaceMember,
  type WorkspaceRole,
  type InviteManyOutcome,
} from "@notrelix/features-workspace/core";
import {
  createUseChangeInvitationRole,
  createUseCreateInvitation,
  createUseInviteMembers,
  createUseMemberMutations,
  createUseResendInvitation,
  createUseRevokeInvitation,
  createUseWorkspaceInvitations,
  formatCopy,
  useWorkspaceMembersCopy,
  WorkspaceMembersSurface,
  WorkspaceSetupFrame,
  useWorkspaceTeamsCopy,
  type InvitationEntryOptions,
  type JobTitleOutcome,
  type MemberWriteTarget,
  type MembersTab,
  type WorkspaceMembersCopy,
} from "@notrelix/features-workspace/web";
import {
  describeWorkspaceFailure,
  GUEST_INVITES_OFF_CODE,
  parseInvitationEntryRefusals,
  type InvitationEntryRefusalReason,
  PENDING_INVITATION_EXISTS_CODE,
  SEAT_UNAVAILABLE_RULE,
  SEATS_ON_HOLD_RULE,
} from "@notrelix/features-workspace/core";
import { useFormatters } from "@notrelix/i18n";
import { useAppRuntime } from "@notrelix/runtime-web";
import { SeatInviteDialog } from "./billing/seat-invite";
import { useInviteSeats } from "./billing/use-invite-seats";
import { useBillingManagers } from "./billing/use-billing";
import { useWorkspaceContext } from "@/providers/workspace-provider";
import {
  toastFailure,
  toastNamedFailure,
} from "@/shell/workspace/failure-toast";
import { sectionState } from "@/shell/workspace/section-state";
import { useIdSet } from "@/shell/workspace/use-id-set";
import { useNow } from "@/shell/workspace/use-now";
import { useSetupFrame } from "@/shell/workspace/use-setup-frame";
import { useWorkspaceViewer } from "@/shell/workspace/use-workspace-viewer";
import { useSpaceHooks } from "@/shell/workspace/use-workspace-spaces";
import { useMemberCustomRoles } from "./use-member-custom-roles";

/** The producer refuses an invitation for a person who is already an Active member. */
const ALREADY_MEMBER_CODE = "workspaces.invitation.already-member";

function recoveryHint(copy: WorkspaceMembersCopy) {
  return (failure: WorkspaceFailure): string => {
    switch (failure.kind) {
      case "forbidden":
        return copy.toasts.forbidden;
      case "conflict":
        return copy.toasts.conflict;
      case "not-found":
        return copy.toasts.notFound;
      case "network":
        return copy.toasts.network;
      default:
        return copy.toasts.unknown;
    }
  };
}

/**
 * Members and invitations (WX-MEM-001): composes the Workspaces member and
 * invitation producers into the pure surface; every outcome is reported with
 * the producer's own rule message when it sends one.
 */
export function MembersPage() {
  const { workspaceId, workspace } = useWorkspaceContext();
  const copy = useWorkspaceMembersCopy();
  const formatters = useFormatters();
  const now = useNow();
  const navigate = useNavigate();
  const search = useSearch({ strict: false }) as {
    tab?: MembersTab;
    invite?: "seats";
  };
  const tab: MembersTab =
    search.tab === "invitations" ? "invitations" : "members";
  const { api: runtimeClient } = useAppRuntime();

  const hooks = useMemo(() => {
    const deps = { api: runtimeClient.api, endpoints: runtimeClient.endpoints };
    return {
      useMemberMutations: createUseMemberMutations(deps),
      useInvitations: createUseWorkspaceInvitations(deps),
      useCreateInvitation: createUseCreateInvitation(deps),
      useInviteMembers: createUseInviteMembers(deps),
      useRevokeInvitation: createUseRevokeInvitation(deps),
      useResendInvitation: createUseResendInvitation(deps),
      useChangeInvitationRole: createUseChangeInvitationRole(deps),
    };
  }, [runtimeClient]);

  const viewer = useWorkspaceViewer(workspaceId);
  const teamsCopy = useWorkspaceTeamsCopy();
  const frame = useSetupFrame("members");
  const admin = isWorkspaceAdmin(viewer.role);
  const invitations = hooks.useInvitations(workspaceId, { enabled: admin });
  const mutations = hooks.useMemberMutations(workspaceId);
  const createInvitation = hooks.useCreateInvitation(workspaceId);
  const inviteMembers = hooks.useInviteMembers(workspaceId);
  const [inviteResults, setInviteResults] = useState<
    readonly InviteManyOutcome[] | null
  >(null);
  const revokeInvitation = hooks.useRevokeInvitation(workspaceId);
  const resendInvitation = hooks.useResendInvitation(workspaceId);
  const changeInvitationRole = hooks.useChangeInvitationRole(workspaceId);
  const pendingMembers = useIdSet();
  const pendingInvitations = useIdSet();
  const [inviteError, setInviteError] = useState<string | null>(null);
  // Entries the producer refused, shown under the entry (`kind:targetId`).
  const [entryRefusals, setEntryRefusals] = useState<
    ReadonlyMap<string, InvitationEntryRefusalReason>
  >(() => new Map());
  const [inviteResetKey, setInviteResetKey] = useState(0);
  const hint = useMemo(() => recoveryHint(copy), [copy]);

  // What the inviter may name on an invitation: a kind they hold no action for is not offered. Naming
  // Teams needs `ManageTeams`, naming Spaces `ManageSpaces`, and both kinds together need both; the
  // producer checks every entry again.
  const spaceHooks = useSpaceHooks();
  const teamList = spaceHooks.useWorkspaceTeams(workspaceId, admin);
  const spaceTree = spaceHooks.useSpaceTree(workspaceId);
  const entryOptions = useMemo<InvitationEntryOptions | null>(() => {
    if (!admin) return null;
    return {
      teams: viewer.can("ManageTeams")
        ? (teamList.data ?? []).map((team) => ({
            id: team.id,
            name: team.name,
          }))
        : null,
      spaces: viewer.can("ManageSpaces")
        ? (spaceTree.data ?? [])
            .filter((space) => !space.isArchived)
            .map((space) => ({ id: space.id, name: space.name }))
        : null,
    };
  }, [admin, spaceTree.data, teamList.data, viewer]);

  const onSaveJobTitle = useCallback(
    async (
      member: WorkspaceMember,
      jobTitle: string | null,
    ): Promise<JobTitleOutcome> => {
      try {
        await mutations.updateJobTitle.mutateAsync({
          userId: member.userId,
          expectedVersion: member.version,
          jobTitle,
        });
      } catch (error) {
        const failure = describeWorkspaceFailure(error);
        if (failure.kind === "conflict") return { kind: "conflict" };
        if (failure.kind === "forbidden") return { kind: "denied" };
        if (failure.kind === "validation" || failure.kind === "rule")
          return { kind: "invalid" };
        return { kind: "failed" };
      }
      toast.success(
        formatCopy(copy.toasts.jobTitleSaved, { name: member.name }),
      );
      return { kind: "saved" };
    },
    [copy, mutations.updateJobTitle],
  );

  const run = useCallback(
    (
      member: WorkspaceMember,
      action: (target: MemberWriteTarget) => Promise<unknown>,
      messages: { success: string; failure: string },
    ) => {
      pendingMembers.add(member.userId);
      action({ userId: member.userId, expectedVersion: member.version })
        .then(() =>
          toast.success(formatCopy(messages.success, { name: member.name })),
        )
        .catch((error: unknown) =>
          toastNamedFailure(
            formatCopy(messages.failure, { name: member.name }),
            error,
            (failure) =>
              failure.ruleCode === SEATS_ON_HOLD_RULE
                ? copy.toasts.seatsOnHold
                : failure.ruleCode === SEAT_UNAVAILABLE_RULE
                  ? copy.toasts.seatUnavailable
                  : null,
            hint,
          ),
        )
        .finally(() => pendingMembers.remove(member.userId));
    },
    [copy, hint, pendingMembers],
  );

  const onChangeRole = useCallback(
    (member: WorkspaceMember, role: WorkspaceRole) =>
      run(
        member,
        (target) => mutations.updateRole.mutateAsync({ ...target, role }),
        {
          success: formatCopy(copy.toasts.roleChanged, {
            name: "{{name}}",
            role: copy.roles[role],
          }),
          failure: copy.toasts.roleFailed,
        },
      ),
    [copy, mutations.updateRole, run],
  );

  const memberRows = viewer.members.data;
  const changeBuiltInRole = useCallback(
    (member: WorkspaceMember, role: WorkspaceRole) => {
      // On a repeat the row already has the role, at a newer version than the open dialog read.
      const row = memberRows?.find((m) => m.userId === member.userId);
      return mutations.updateRole.mutateAsync({
        userId: member.userId,
        expectedVersion: (row?.role === role ? row : member).version,
        role,
      });
    },
    [memberRows, mutations.updateRole],
  );
  const customRoles = useMemberCustomRoles({
    workspaceId,
    enabled: admin,
    copy,
    // The roles themselves are managed in Account administration, which the workspace Owner opens.
    manageHref:
      viewer.role === "owner" ? `/workspaces/${workspaceId}/admin/roles` : null,
    changeBuiltInRole,
  });

  // Seats are a billing figure: asked only for a person the billing managers name.
  const billingManagers = useBillingManagers(
    workspaceId,
    viewer.canListMembers,
  );
  const inviteSeats = useInviteSeats(
    workspaceId,
    billingManagers.some((manager) => manager.userId === viewer.userId),
  );

  const onInvite = useCallback(
    (input: CreateWorkspaceInvitationInput) => {
      setInviteError(null);
      setEntryRefusals(new Map());
      // One pending invitation per address (the producer's rule): say so in
      // the member's language before sending. The producer still decides.
      const waiting = pendingInvitationFor(
        invitations.data ?? [],
        input.email,
        now,
      );
      if (waiting) {
        setInviteError(
          formatCopy(copy.invitations.alreadyPending, { email: waiting.email }),
        );
        return;
      }
      createInvitation.mutate(input, {
        onSuccess: () => {
          setInviteResetKey((key) => key + 1);
          toast.success(
            formatCopy(copy.toasts.invited, { email: input.email }),
          );
        },
        onError: (error) => {
          const failure = describeWorkspaceFailure(error);
          if (failure.errorCode === ALREADY_MEMBER_CODE) {
            // The producer refused: that person is an Active member. Shown next to the field.
            setInviteError(
              formatCopy(copy.invitations.alreadyMember, {
                email: input.email,
              }),
            );
            return;
          }
          // Guest invitations are switched off in the workspace settings: say who can switch them on.
          if (failure.errorCode === GUEST_INVITES_OFF_CODE) {
            setInviteError(copy.invitations.guestInvitesOff);
            return;
          }
          const fieldMessage =
            Object.values(failure.fieldErrors).flat()[0] ?? null;
          // Someone else invited this address a moment ago: the same words as the check before sending.
          if (failure.errorCode === PENDING_INVITATION_EXISTS_CODE) {
            setInviteError(
              formatCopy(copy.invitations.alreadyPending, {
                email: input.email,
              }),
            );
            return;
          }
          // The producer names each entry it refused: the reason shows under that entry.
          const refusedEntries = parseInvitationEntryRefusals(error);
          if (refusedEntries.length > 0) {
            setEntryRefusals(
              new Map(
                refusedEntries.map((entry) => [
                  `${entry.kind}:${entry.targetId}`,
                  entry.reason,
                ]),
              ),
            );
            return;
          }
          // The inviter's own email is not confirmed: say that and offer the link again, not "cannot grant".
          if (failure.reason === "email-not-confirmed") {
            toastFailure(
              formatCopy(copy.toasts.inviteFailed, { email: input.email }),
              error,
              hint,
            );
            return;
          }
          // A refusal of an invitation that names Teams or Spaces: the inviter cannot grant one of them.
          if (failure.kind === "forbidden" && input.initialEntries?.length) {
            setInviteError(copy.invitations.entries.refused);
            return;
          }
          if (failure.kind === "validation" || failure.kind === "rule") {
            // Shown next to the field; the typed address is kept.
            setInviteError(
              fieldMessage ?? failure.detail ?? copy.toasts.unknown,
            );
            return;
          }
          toastFailure(
            formatCopy(copy.toasts.inviteFailed, { email: input.email }),
            error,
            hint,
          );
        },
      });
    },
    [copy, createInvitation, hint, invitations.data, now],
  );

  // Several addresses typed at once go in one request, with their initial Team and Space entries: the producer
  // decides each address on its own and the dialog lists every outcome. A caller who may not name one of the
  // entries is refused for the whole request, like a single invitation.
  const onInviteMany = useCallback(
    async (inputs: readonly CreateWorkspaceInvitationInput[]) => {
      setInviteError(null);
      try {
        const outcomes = await inviteMembers.mutateAsync(inputs);
        setInviteResults(outcomes);
        if (outcomes.every((row) => row.outcome === "sent"))
          setInviteResetKey((key) => key + 1);
      } catch (error) {
        if (
          describeWorkspaceFailure(error).kind === "forbidden" &&
          inputs.some((input) => input.initialEntries?.length)
        ) {
          setInviteError(copy.invitations.entries.refused);
          return;
        }
        toastFailure(
          formatCopy(copy.toasts.inviteFailed, {
            email: inputs[0]?.email ?? "",
          }),
          error,
          hint,
        );
      }
    },
    [copy, hint, inviteMembers],
  );

  const onChangeInvitationRole = useCallback(
    (
      invitation: WorkspaceInvitation,
      role: CreateWorkspaceInvitationInput["role"],
    ) => {
      pendingInvitations.add(invitation.id);
      // mutateAsync, not mutate with callbacks: those only fire for the latest call, so a second row's
      // write would leave this row busy and its outcome unreported.
      changeInvitationRole
        .mutateAsync({
          invitationId: invitation.id,
          role,
          expectedVersion: invitation.version,
        })
        .then(() =>
          toast.success(
            formatCopy(copy.toasts.invitationRoleChanged, {
              email: invitation.email,
              role: copy.roles[role],
            }),
          ),
        )
        .catch((error: unknown) =>
          toastFailure(
            formatCopy(copy.toasts.invitationRoleFailed, {
              email: invitation.email,
            }),
            error,
            hint,
          ),
        )
        .finally(() => pendingInvitations.remove(invitation.id));
    },
    [changeInvitationRole, copy, hint, pendingInvitations],
  );

  const onResend = useCallback(
    (invitation: WorkspaceInvitation) => {
      pendingInvitations.add(invitation.id);
      resendInvitation
        .mutateAsync(invitation.id)
        .then(() =>
          toast.success(
            formatCopy(copy.toasts.resent, { email: invitation.email }),
          ),
        )
        .catch((error: unknown) =>
          toastFailure(
            formatCopy(copy.toasts.resendFailed, { email: invitation.email }),
            error,
            hint,
          ),
        )
        .finally(() => pendingInvitations.remove(invitation.id));
    },
    [copy, hint, pendingInvitations, resendInvitation],
  );

  const onRevoke = useCallback(
    (invitation: WorkspaceInvitation) => {
      pendingInvitations.add(invitation.id);
      revokeInvitation
        .mutateAsync(invitation.id)
        .then(() =>
          toast.success(
            formatCopy(copy.toasts.revoked, { email: invitation.email }),
          ),
        )
        .catch((error: unknown) =>
          toastFailure(
            formatCopy(copy.toasts.revokeFailed, { email: invitation.email }),
            error,
            hint,
          ),
        )
        .finally(() => pendingInvitations.remove(invitation.id));
    },
    [copy, hint, pendingInvitations, revokeInvitation],
  );

  return (
    <WorkspaceSetupFrame
      copy={teamsCopy}
      frame={frame}
      hideNav={viewer.role === "guest"}
    >
      <WorkspaceMembersSurface
        copy={copy}
        formatters={formatters}
        now={now}
        workspaceName={workspace?.name ?? null}
        viewer={{ userId: viewer.userId, role: viewer.role }}
        members={
          // A Guest reads only their own row; the list is closed to them.
          viewer.role === "guest"
            ? sectionState(
                viewer.mine,
                viewer.mine.data ? [viewer.mine.data] : undefined,
              )
            : sectionState(viewer.members, viewer.members.data)
        }
        invitations={admin ? sectionState(invitations, invitations.data) : null}
        tab={tab}
        onTabChange={(next) =>
          void navigate({
            to: "/workspaces/$workspaceId/members",
            params: { workspaceId },
            search: next === "invitations" ? { tab: "invitations" } : {},
            replace: true,
          } as never)
        }
        pendingMemberIds={pendingMembers.ids}
        pendingInvitationIds={pendingInvitations.ids}
        inviting={createInvitation.isPending}
        inviteError={inviteError}
        entryRefusals={entryRefusals}
        inviteResetKey={inviteResetKey}
        onChangeRole={onChangeRole}
        customRoles={customRoles}
        onExplain={
          admin
            ? (member) =>
                void navigate({
                  to: "/workspaces/$workspaceId/access",
                  params: { workspaceId },
                  search: { userId: member.userId },
                })
            : null
        }
        onRemove={(member) =>
          run(member, (target) => mutations.remove.mutateAsync(target), {
            success: copy.toasts.removed,
            failure: copy.toasts.removeFailed,
          })
        }
        onSuspend={(member) =>
          run(member, (target) => mutations.suspend.mutateAsync(target), {
            success: copy.toasts.suspended,
            failure: copy.toasts.suspendFailed,
          })
        }
        onActivate={(member) =>
          run(member, (target) => mutations.activate.mutateAsync(target), {
            success: copy.toasts.activated,
            failure: copy.toasts.activateFailed,
          })
        }
        onSaveJobTitle={admin ? onSaveJobTitle : undefined}
        entryOptions={entryOptions}
        inviteSeats={inviteSeats}
        onInvite={onInvite}
        onInviteMany={onInviteMany}
        inviteResults={inviteResults}
        onDismissInviteResults={() => setInviteResults(null)}
        onResend={onResend}
        onChangeInvitationRole={onChangeInvitationRole}
        onRevoke={onRevoke}
        onRetryMembers={() =>
          void (
            viewer.role === "guest" ? viewer.mine : viewer.members
          ).refetch()
        }
        onRetryInvitations={() => void invitations.refetch()}
      />
      <SeatInviteDialog
        open={admin && search.invite === "seats"}
        onClose={() =>
          void navigate({
            to: "/workspaces/$workspaceId/members",
            params: { workspaceId },
            search: {},
            replace: true,
          } as never)
        }
        createInvitation={createInvitation.mutateAsync}
      />
    </WorkspaceSetupFrame>
  );
}
