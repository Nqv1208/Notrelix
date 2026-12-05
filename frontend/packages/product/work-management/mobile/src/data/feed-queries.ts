import { useMemo } from "react";
import { useQuery } from "@tanstack/react-query";
import type { OperationResponse } from "@notrelix/contracts";
import {
  homeFeedKey,
  homeFeedPath,
  myWorkExtendedKey,
  myWorkExtendedPath,
  toHomeFeed,
  toMyWorkExtended,
  type HomeFeedResponse,
  type MyWorkExtendedResponse,
} from "@notrelix/work-management-state";
import { useWorkHost } from "../host/work-host";

export function useMyWork() {
  const { client, workspaceId } = useWorkHost();
  return useQuery({
    queryKey: myWorkExtendedKey(workspaceId),
    enabled: Boolean(workspaceId),
    staleTime: 30_000,
    queryFn: async () =>
      toMyWorkExtended(
        await client.api.get<MyWorkExtendedResponse | null>(
          myWorkExtendedPath(workspaceId),
        ),
      ),
  });
}

export function useHomeFeed() {
  const { client, workspaceId } = useWorkHost();
  return useQuery({
    queryKey: homeFeedKey(workspaceId),
    enabled: Boolean(workspaceId),
    staleTime: 30_000,
    queryFn: async () =>
      toHomeFeed(
        await client.api.get<HomeFeedResponse | null>(
          homeFeedPath(workspaceId),
        ),
      ),
  });
}

type BoardListResponse = OperationResponse<
  "WorkManagement.Boards.ListWorkspaceBoards",
  200
>;

export interface BoardEntry {
  readonly id: string;
  readonly title: string;
  readonly spaceId: string | null;
  readonly isPrivate: boolean;
  readonly canAddItems: boolean;
  readonly archived: boolean;
}

export function toBoardEntries(dto: BoardListResponse | null): BoardEntry[] {
  return (dto ?? []).flatMap((board) =>
    board.id
      ? [
          {
            id: board.id,
            title: board.title ?? "",
            spaceId: board.spaceId ?? null,
            isPrivate: (board.visibility ?? "").toLowerCase() === "private",
            canAddItems:
              (board as { canAddItems?: boolean }).canAddItems !== false,
            archived: (board as { isArchived?: boolean }).isArchived === true,
          },
        ]
      : [],
  );
}

/** The Boards the member can read: names for rows, placement for Spaces, targets for quick add. */
export function useBoardEntries() {
  const { client, workspaceId } = useWorkHost();
  return useQuery({
    queryKey: ["work-management-mobile", workspaceId, "boards"] as const,
    enabled: Boolean(workspaceId),
    staleTime: 30_000,
    queryFn: async () =>
      toBoardEntries(
        await client.api.get<BoardListResponse | null>(
          client.endpoints.boards.listByWorkspaceId(workspaceId),
        ),
      ),
  });
}

export function useBoardNames(
  boards: readonly BoardEntry[] | undefined,
): ReadonlyMap<string, string> {
  return useMemo(
    () => new Map((boards ?? []).map((board) => [board.id, board.title])),
    [boards],
  );
}
