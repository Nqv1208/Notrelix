import { useMemo } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  createSpacesService,
  type SpaceNode,
} from "@notrelix/features-workspace/core";
import { useWorkHost } from "../host/work-host";

export function useSpaceTree() {
  const { client, workspaceId } = useWorkHost();
  const service = useMemo(
    () => createSpacesService(client.api, client.endpoints),
    [client],
  );
  return useQuery<SpaceNode[]>({
    queryKey: ["work-management-mobile", workspaceId, "space-tree"] as const,
    enabled: Boolean(workspaceId),
    staleTime: 30_000,
    queryFn: () => service.getTree(workspaceId),
  });
}
