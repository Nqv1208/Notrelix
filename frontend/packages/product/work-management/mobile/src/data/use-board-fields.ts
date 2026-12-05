import { useQuery } from "@tanstack/react-query";
import type { Board, FieldDefinition } from "@notrelix/work-management-core";
import { useWorkManagementServices } from "@notrelix/work-management-state";
import { useWorkHost } from "../host/work-host";

export const boardFieldsKey = (workspaceId: string, boardId: string) =>
  ["work-management-mobile", workspaceId, "board-fields", boardId] as const;

export interface BoardFields {
  readonly board: Board;
  readonly fieldDefinitions: readonly FieldDefinition[];
}

/**
 * The fields (status options, properties) and members of the item's Board. The
 * read asks for one item per lane: the screen needs the schema, not the cards.
 */
export function useBoardFields(boardId: string | undefined) {
  const { workspaceId } = useWorkHost();
  const { boards } = useWorkManagementServices();
  return useQuery<BoardFields>({
    queryKey: boardFieldsKey(workspaceId, boardId ?? "pending"),
    enabled: Boolean(boardId && workspaceId),
    staleTime: 60_000,
    queryFn: async () => {
      const read = await boards.getFullBoard(boardId!, {
        workspaceId,
        page: { size: 1, filter: "", sort: "" },
      });
      return { board: read.board, fieldDefinitions: read.fieldDefinitions };
    },
  });
}
