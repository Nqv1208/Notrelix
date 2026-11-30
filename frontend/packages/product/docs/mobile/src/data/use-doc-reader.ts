import { useMemo } from "react";
import { useQuery } from "@tanstack/react-query";
import type { Block, PageComment } from "@notrelix/docs-core";
import {
  createBlockApi,
  createCommentApi,
  createPageApi,
  docsQueryKeys,
  type DocsApiClient,
  type PageApiEndpoints,
} from "@notrelix/docs-state";
import { useDocsHost } from "../host/docs-host";
import type { MobileDocumentStatus } from "../components/doc-status-view";

/** A page the viewer cannot read looks the same as one that does not exist. */
export function isNoAccess(error: unknown): boolean {
  const status = (error as { status?: number } | null)?.status;
  return status === 401 || status === 403 || status === 404;
}

/** The reads the reader makes: the page, its blocks, its comments and (on demand) the pages around it. */
export function useDocReader(pageId: string, wantTree: boolean) {
  const { client, workspaceId } = useDocsHost();
  const apis = useMemo(() => {
    const api = client.api as unknown as DocsApiClient;
    const endpoints = client.endpoints as unknown as PageApiEndpoints;
    return {
      pages: createPageApi(api, endpoints),
      blocks: createBlockApi(api, endpoints),
      comments: createCommentApi(api, endpoints),
    };
  }, [client]);
  const enabled = Boolean(workspaceId && pageId);

  const detail = useQuery({
    queryKey: docsQueryKeys.detail(workspaceId, pageId),
    enabled,
    queryFn: async () => {
      const page = await apis.pages.getDetail(pageId);
      // A page of another workspace is out of scope for this screen.
      if (page.workspaceId !== workspaceId)
        throw Object.assign(new Error("Page of another workspace"), {
          status: 404,
        });
      return page;
    },
  });
  const blocks = useQuery<Block[]>({
    queryKey: docsQueryKeys.blocks(workspaceId, pageId),
    enabled: enabled && detail.isSuccess,
    queryFn: () => apis.blocks.getList(pageId),
  });
  const comments = useQuery<PageComment[]>({
    queryKey: docsQueryKeys.comments(workspaceId, pageId),
    enabled: enabled && detail.isSuccess,
    queryFn: () => apis.comments.getList(pageId),
  });
  const tree = useQuery({
    queryKey: docsQueryKeys.list(workspaceId),
    enabled: enabled && wantTree,
    queryFn: () => apis.pages.getList(workspaceId),
  });

  const failed = detail.error ?? blocks.error;
  const status: MobileDocumentStatus | undefined =
    failed && isNoAccess(failed)
      ? { kind: "forbidden" }
      : failed
        ? {
            kind: "error",
            onRetry: () => {
              void detail.refetch();
              void blocks.refetch();
            },
          }
        : detail.isPending || blocks.isPending
          ? { kind: "loading" }
          : undefined;

  return {
    page: detail.data,
    blocks: blocks.data,
    comments,
    tree,
    status,
    refreshing: detail.isRefetching || blocks.isRefetching,
    refresh: () => {
      void detail.refetch();
      void blocks.refetch();
      void comments.refetch();
    },
  };
}
