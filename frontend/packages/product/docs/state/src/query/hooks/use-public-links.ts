import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { createPublicPageApi } from "../../api/public-page.api";
import type { DocsApiClient, PageApiEndpoints } from "../../api/page.api";
import { docsQueryKeys } from "../keys";

/**
 * The open public links of a page. A person who may not share the page gets 403 and no retry: the Share dialog then
 * simply has no public link section.
 */
export function createUsePublicLinks(
  api: DocsApiClient,
  endpoints: PageApiEndpoints,
) {
  const links = createPublicPageApi(api, endpoints);
  return function usePublicLinks(workspaceId: string, pageId: string) {
    return useQuery({
      queryKey: docsQueryKeys.publicLinks(workspaceId, pageId),
      queryFn: () => links.list(pageId),
      enabled: !!workspaceId && !!pageId,
      retry: (count, error) =>
        (error as { status?: number }).status === 403 ? false : count < 2,
    });
  };
}

/** Makes a public link (the token is returned once), turns one off and replaces the token of one. */
export function createUsePublicLinkMutations(
  api: DocsApiClient,
  endpoints: PageApiEndpoints,
) {
  const links = createPublicPageApi(api, endpoints);
  return function usePublicLinkMutations(workspaceId: string, pageId: string) {
    const queryClient = useQueryClient();
    const settled = () =>
      queryClient.invalidateQueries({
        queryKey: docsQueryKeys.publicLinks(workspaceId, pageId),
      });
    return {
      create: useMutation({
        mutationFn: (days: number) => links.create(pageId, days),
        onSettled: settled,
      }),
      revoke: useMutation({
        mutationFn: (linkId: string) => links.revoke(pageId, linkId),
        onSettled: settled,
      }),
      rotate: useMutation({
        mutationFn: (linkId: string) => links.rotate(pageId, linkId),
        onSettled: settled,
      }),
    };
  };
}
