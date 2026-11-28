import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  createPageFollowingApi,
  type PageFollowing,
} from "../../api/page-following.api";
import type { DocsApiClient, PageApiEndpoints } from "../../api/page.api";
import { docsQueryKeys } from "../keys";

/** Reads and toggles whether the viewer follows the page; the toggle shows at once and is read back after. */
export function createUsePageFollowing(
  api: DocsApiClient,
  endpoints: PageApiEndpoints,
) {
  const followingApi = createPageFollowingApi(api, endpoints);
  return function usePageFollowing(workspaceId: string, pageId: string) {
    const queryClient = useQueryClient();
    const key = docsQueryKeys.following(workspaceId, pageId);
    const query = useQuery({
      queryKey: key,
      queryFn: () => followingApi.get(pageId),
      enabled: Boolean(workspaceId && pageId),
    });
    const toggle = useMutation({
      mutationFn: (following: boolean) => followingApi.set(pageId, following),
      onMutate: async (following) => {
        await queryClient.cancelQueries({ queryKey: key });
        const previous = queryClient.getQueryData<PageFollowing>(key);
        if (previous) queryClient.setQueryData(key, { ...previous, following });
        return { previous };
      },
      onError: (_error, _following, context) => {
        if (context?.previous) queryClient.setQueryData(key, context.previous);
      },
      onSettled: () => {
        queryClient.invalidateQueries({ queryKey: key });
      },
    });
    return { query, toggle };
  };
}
