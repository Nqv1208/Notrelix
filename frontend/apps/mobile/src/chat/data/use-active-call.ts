import { useMemo } from "react";
import { useQuery } from "@tanstack/react-query";
import { createChatService, type ChatCall } from "@notrelix/features-chat/core";
import { chatQueryKeys } from "@notrelix/features-chat/query/keys";
import { useChatHost } from "../host/host-context";

/** The ringing or active call of a space; a call frame refetches it. Calls themselves are not placed on the phone. */
export function useActiveCall(spaceId: string): ChatCall | null {
  const { client, workspaceId } = useChatHost();
  const service = useMemo(
    () => createChatService(client.api, client.endpoints),
    [client],
  );
  const query = useQuery({
    queryKey: chatQueryKeys.activeCall(workspaceId, spaceId),
    queryFn: () => service.getActiveCall(workspaceId, spaceId),
    enabled: Boolean(spaceId),
    staleTime: 15_000,
    retry: false,
  });
  const call = query.data ?? null;
  return call && call.state !== "ended" ? call : null;
}
