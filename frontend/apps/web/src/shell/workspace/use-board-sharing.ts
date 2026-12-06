import { useCallback, useMemo } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { endpoints } from "@notrelix/contracts";
import type {
  OperationRequestBody,
  OperationResponse,
} from "@notrelix/contracts";
import { workspaceQueryKey } from "@notrelix/query";
import { useAppRuntime } from "@notrelix/runtime-web";
import {
  planLevelChange,
  planRemoval,
  toBoardSharingData,
  type BoardSharingData,
  type SharingLevel,
  type SharingWrite,
} from "@notrelix/work-management-web";

/** The resource kind Governance names a Board by. */
const BOARD_KIND = "work-management.board";

type Entry = BoardSharingData["entries"][number];

type PendingRows = OperationResponse<
  "Workspaces.Invitations.ListResourceInvitations",
  200
>;

function toPending(rows: PendingRows | undefined) {
  return (rows ?? []).map((row) => ({
    id: row.id ?? "",
    email: row.email ?? "",
    issuedByYou: row.issuedByYou === true,
    canManage: row.canManage === true,
    invitedByName: row.invitedByName ?? "",
    expiresAt: row.expiresAt ?? "",
  }));
}

/**
 * The Board's own permissions, the history and who would lose the Board when it
 * goes Private (`WorkManagement.Boards.GetSharing`), with the writes the dialog
 * offers: change a permission, remove one, make the Board Private (adding the
 * chosen people first, `WorkManagement.Boards.MakePrivate`).
 *
 * An entry's id is the person's user id or the Team's id. A permission is
 * changed or removed with the operation that holds it: an explicit grant by
 * `Governance.ResourcePermissions.Grant` / `Revoke`, a Board membership by
 * `WorkManagement.Boards.UpdateMemberRole` / `RemoveMember` (see
 * `planLevelChange` and `planRemoval`).
 */
export function useBoardSharing(
  workspaceId: string,
  boardId: string,
  enabled: boolean,
) {
  const { api } = useAppRuntime();
  const client = useQueryClient();
  const key = workspaceQueryKey(workspaceId, "board-sharing", boardId);
  const query = useQuery({
    queryKey: key,
    queryFn: async () =>
      toBoardSharingData(
        await api.api.get<
          OperationResponse<"WorkManagement.Boards.GetSharing", 200>
        >(endpoints.boards.sharing(boardId), { skipGlobalErrorToast: true }),
      ),
    enabled,
    staleTime: 10_000,
    retry: false,
  });
  const { refetch } = query;
  // The Board's pending guest invitations (UC-WM-A20): read only by a manager of the Board.
  const invitationsKey = workspaceQueryKey(
    workspaceId,
    "board-invitations",
    boardId,
  );
  const invitations = useQuery({
    queryKey: invitationsKey,
    queryFn: async () =>
      await api.api.get<
        OperationResponse<"Workspaces.Invitations.ListResourceInvitations", 200>
      >(endpoints.resourceInvitations.list(BOARD_KIND, boardId), {
        skipGlobalErrorToast: true,
      }),
    enabled: enabled && (query.data?.canManage ?? false),
    staleTime: 10_000,
    retry: false,
  });
  // The Board's access, record and lists read the same facts: read them again.
  const refresh = useCallback(async () => {
    await client.invalidateQueries({
      predicate: (candidate) =>
        JSON.stringify(candidate.queryKey).includes(boardId),
    });
    await client.invalidateQueries({
      queryKey: workspaceQueryKey(workspaceId, "boards"),
    });
  }, [boardId, client, workspaceId]);

  // The board version the list showed: a stale one changes nothing, and the list is read again.
  const seenVersion = query.data?.version ?? 0;
  const run = useCallback(
    async (write: SharingWrite) => {
      const version = () => {
        if (seenVersion <= 0) throw new Error("The board version is unknown.");
        return seenVersion;
      };
      switch (write.kind) {
        case "grant": {
          const body: OperationRequestBody<"Governance.ResourcePermissions.Grant"> =
            {
              subjectType: write.subjectType,
              subjectId: write.subjectId,
              level: write.level,
              expectedVersion: write.expectedVersion ?? undefined,
            };
          await api.api.post(
            endpoints.resourcePermissions.list(BOARD_KIND, boardId),
            body,
          );
          return;
        }
        case "revoke":
          await api.api.delete(
            endpoints.resourcePermissions.detail(
              BOARD_KIND,
              boardId,
              write.permissionId,
            ),
          );
          return;
        case "member-role": {
          const body: OperationRequestBody<"WorkManagement.Boards.UpdateMemberRole"> =
            { role: write.role, expectedVersion: version() };
          await api.api.patch(
            endpoints.boards.memberRole(boardId, write.userId),
            body,
            { headers: { "Idempotency-Key": crypto.randomUUID() } },
          );
          return;
        }
        case "member-remove":
          await api.api.delete(
            `${endpoints.boards.member(boardId, write.userId)}?expectedVersion=${version()}`,
            { headers: { "Idempotency-Key": crypto.randomUUID() } },
          );
          return;
      }
    },
    [api, boardId, seenVersion],
  );

  const runAll = useCallback(
    async (writes: readonly SharingWrite[]) => {
      try {
        for (const write of writes) await run(write);
      } finally {
        // A later write may have failed after an earlier one took effect.
        await refresh();
      }
    },
    [refresh, run],
  );

  // The issuer's own row goes through the resource endpoints; anyone else's (a workspace Owner or Admin) through the workspace ones.
  const ownRow = useCallback(
    (invitationId: string) =>
      invitations.data?.find((row) => row.id === invitationId)?.issuedByYou ===
      true,
    [invitations.data],
  );

  const entryOf = useCallback(
    (entryId: string): Entry | undefined =>
      query.data?.entries.find((entry) => entry.id === entryId),
    [query.data],
  );

  return useMemo(
    () => ({
      data: query.data ?? null,
      /** The read is on its way / failed; `reload` reads it again. */
      loading: query.isLoading,
      failed: query.isError && !query.data,
      reload: () => {
        void refetch();
      },
      pendingInvitations: toPending(invitations.data),
      /** The pending invitations as the cache holds them now: after a refused invite, who already sent one. */
      readPendingInvitations: () =>
        toPending(client.getQueryData<PendingRows>(invitationsKey)),
      changeLevel: async (entryId: string, level: SharingLevel) => {
        const entry = entryOf(entryId);
        if (entry) await runAll(planLevelChange(entry, level));
      },
      /** Gives a workspace member a permission on the Board (`Governance.ResourcePermissions.Grant`). */
      invite: (userId: string, level: SharingLevel) =>
        runAll([
          { kind: "grant", subjectType: "User", subjectId: userId, level },
        ]),
      /** Gives a Team of the workspace a permission on the Board; the producer refuses a Team that is not an active one of this workspace. */
      inviteTeam: (teamId: string, level: SharingLevel) =>
        runAll([
          { kind: "grant", subjectType: "Team", subjectId: teamId, level },
        ]),
      /**
       * Sends a pending guest invitation again: a new link, the old one stops working (UC-WM-A20). The issuer
       * uses the resource endpoint; a workspace Owner or Admin acting on another person's row uses the workspace one.
       */
      resendInvitation: async (invitationId: string) => {
        try {
          await api.api.post(
            ownRow(invitationId)
              ? `${endpoints.resourceInvitations.list(BOARD_KIND, boardId)}/${invitationId}/resend`
              : endpoints.workspaces.resendInvitation(
                  workspaceId,
                  invitationId,
                ),
            {},
            { headers: { "Idempotency-Key": crypto.randomUUID() } },
          );
        } finally {
          await refresh();
        }
      },
      /** Revokes a pending guest invitation: its link can no longer be accepted (UC-WM-A20); same two paths as resend. */
      revokeInvitation: async (invitationId: string) => {
        try {
          await api.api.delete(
            ownRow(invitationId)
              ? endpoints.resourceInvitations.detail(
                  BOARD_KIND,
                  boardId,
                  invitationId,
                )
              : endpoints.workspaces.invitation(workspaceId, invitationId),
            { headers: { "Idempotency-Key": crypto.randomUUID() } },
          );
        } finally {
          await refresh();
        }
      },
      /**
       * Invites an outsider by email as a Guest of this Board (UC-WM-A19): the level is Viewer, the only level a
       * guest may hold on a resource (GOV-030). The new invitation shows in the pending list.
       */
      inviteGuest: async (email: string) => {
        try {
          const body: OperationRequestBody<"Workspaces.Invitations.InviteGuestToResource"> =
            { email, level: "Viewer" };
          await api.api.post(
            endpoints.resourceInvitations.list(BOARD_KIND, boardId),
            body,
            { headers: { "Idempotency-Key": crypto.randomUUID() } },
          );
        } finally {
          await refresh();
        }
      },
      /** A workspace Owner takes a board that has no owner (`WorkManagement.Boards.AddMember` as Owner). */
      claimOwner: async (userId: string) => {
        try {
          await api.api.post(
            `/boards/${boardId}/members`,
            { userId, role: "Owner" },
            { headers: { "Idempotency-Key": crypto.randomUUID() } },
          );
        } finally {
          await refresh();
        }
      },
      /** Hands ownership to a board member (`WorkManagement.Boards.UpdateMemberRole` to Owner). */
      makeOwner: async (entryId: string) =>
        runAll([{ kind: "member-role", userId: entryId, role: "Owner" }]),
      remove: async (entryId: string) => {
        const entry = entryOf(entryId);
        if (entry) await runAll(planRemoval(entry));
      },
      makePrivate: async (
        addUserIds: readonly string[],
        addMeAsOwner: boolean,
      ) => {
        const body: OperationRequestBody<"WorkManagement.Boards.MakePrivate"> =
          { addUserIds: [...addUserIds], addMeAsOwner };
        try {
          await api.api.post(endpoints.boards.sharingPrivate(boardId), body, {
            headers: { "Idempotency-Key": crypto.randomUUID() },
          });
        } finally {
          await refresh();
        }
      },
    }),
    [
      api,
      boardId,
      client,
      entryOf,
      invitations.data,
      ownRow,
      workspaceId,
      invitationsKey,
      query.data,
      query.isLoading,
      query.isError,
      refetch,
      refresh,
      runAll,
    ],
  );
}
