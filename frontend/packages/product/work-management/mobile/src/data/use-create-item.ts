import { useCallback, useState } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { hapticError, hapticSuccess, useToast } from "@notrelix/ui-mobile";
import {
  createAssignedItem,
  homeFeedKey,
  myWorkExtendedKey,
  wmQueryKeys,
} from "@notrelix/work-management-state";
import { copy } from "../copy";
import { useWorkHost } from "../host/work-host";

export interface NewItemInput {
  readonly boardId: string;
  readonly name: string;
  readonly descriptionMd?: string;
  /** `YYYY-MM-DD`. */
  readonly dueDay?: string;
  /** The Status option to start in; absent: To do. */
  readonly statusOptionId?: string;
}

/** Creates an item assigned to the viewer, in To do; resolves true when it was created. */
export function useCreateItem() {
  const { client, workspaceId, viewer } = useWorkHost();
  const queryClient = useQueryClient();
  const toast = useToast();
  const [submitting, setSubmitting] = useState(false);

  const create = useCallback(
    async (input: NewItemInput): Promise<boolean> => {
      setSubmitting(true);
      try {
        await createAssignedItem(client.api, { ...input, userId: viewer.id });
        hapticSuccess();
        toast.show({ message: copy.quickAdd.created, tone: "success" });
        await Promise.all([
          queryClient.invalidateQueries({
            queryKey: myWorkExtendedKey(workspaceId),
          }),
          queryClient.invalidateQueries({ queryKey: homeFeedKey(workspaceId) }),
          queryClient.invalidateQueries({
            queryKey: wmQueryKeys.fullBoard(workspaceId, input.boardId),
          }),
        ]);
        return true;
      } catch {
        hapticError();
        toast.show({ message: copy.quickAdd.failed, tone: "danger" });
        return false;
      } finally {
        setSubmitting(false);
      }
    },
    [client, queryClient, toast, viewer.id, workspaceId],
  );

  return { create, submitting };
}
