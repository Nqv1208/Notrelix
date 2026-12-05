import { useQuery } from "@tanstack/react-query";
import type { OperationResponse } from "@notrelix/contracts";
import {
  toBoardSharingData,
  type BoardSharingData,
} from "@notrelix/work-management-state";
import { useWorkHost } from "../host/work-host";

export type ShareState = "loading" | "ready" | "no-access" | "error";

/**
 * Who can open the board and at what level (`WorkManagement.Boards.GetSharing`),
 * read once the Share sheet opens. A person who may not see the list gets the
 * same NotFound as for a board that does not exist: it is "no access", never a
 * retry.
 */
export function useBoardSharingRead(boardId: string, enabled: boolean) {
  const { client, workspaceId } = useWorkHost();
  const query = useQuery<BoardSharingData>({
    queryKey: ["work-management-mobile", workspaceId, "board-sharing", boardId],
    enabled: enabled && Boolean(boardId),
    staleTime: 10_000,
    retry: false,
    queryFn: async () =>
      toBoardSharingData(
        await client.api.get<
          OperationResponse<"WorkManagement.Boards.GetSharing", 200>
        >(client.endpoints.boards.sharing(boardId), {
          skipGlobalErrorToast: true,
        }),
      ),
  });
  const kind = (query.error as { kind?: string } | null)?.kind;
  const state: ShareState =
    kind === "not_found" || kind === "forbidden"
      ? "no-access"
      : query.data
        ? "ready"
        : query.isError
          ? "error"
          : "loading";
  return { state, data: query.data, refetch: () => void query.refetch() };
}
