import { useMutation, useQueryClient } from "@tanstack/react-query";
import { wmQueryKeys } from "../queries/keys";
import { useWorkManagementServices } from "../services";

/** Brings a deleted comment back: the Undo of the delete toast, or a moderator restoring one. */
export function useRestoreCardUpdate(cardId: string, workspaceId: string) {
  const queryClient = useQueryClient();
  const { comments } = useWorkManagementServices();

  return useMutation({
    mutationFn: (updateId: string) => comments.restoreCardUpdate(updateId),
    onSettled: () => {
      queryClient.invalidateQueries({
        queryKey: wmQueryKeys.cardUpdates(workspaceId, cardId),
      });
    },
  });
}
