import { workspaceQueryKey } from "@notrelix/query";

export const docsQueryKeys = {
  all: (workspaceId: string) => workspaceQueryKey(workspaceId, "documents"),
  tree: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "documents", "tree"),
  list: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "documents", "list"),
  detail: (workspaceId: string, pageId: string) =>
    workspaceQueryKey(workspaceId, "documents", "detail", pageId),
  trash: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "documents", "trash"),
  breadcrumb: (workspaceId: string, pageId: string) =>
    workspaceQueryKey(workspaceId, "documents", "breadcrumb", pageId),
  blocks: (workspaceId: string, pageId: string) =>
    workspaceQueryKey(workspaceId, "documents", "blocks", pageId),
  attachments: (workspaceId: string, pageId: string) =>
    workspaceQueryKey(workspaceId, "documents", "attachments", pageId),
  attachmentContent: (
    workspaceId: string,
    pageId: string,
    attachmentId: string,
  ) =>
    workspaceQueryKey(
      workspaceId,
      "documents",
      "attachment-content",
      pageId,
      attachmentId,
    ),
  comments: (workspaceId: string, pageId: string) =>
    workspaceQueryKey(workspaceId, "documents", "comments", pageId),
  commentReadState: (workspaceId: string, pageId: string) =>
    workspaceQueryKey(workspaceId, "documents", "comment-read-state", pageId),
  activity: (workspaceId: string, pageId: string, page: number) =>
    workspaceQueryKey(workspaceId, "documents", "activity", pageId, page),
  permissions: (workspaceId: string, pageId: string) =>
    workspaceQueryKey(workspaceId, "documents", "permissions", pageId),
  publicLinks: (workspaceId: string, pageId: string) =>
    workspaceQueryKey(workspaceId, "documents", "public-links", pageId),
  linkedItems: (workspaceId: string, pageId: string) =>
    workspaceQueryKey(workspaceId, "documents", "linked-items", pageId),
  backlinks: (workspaceId: string, pageId: string) =>
    workspaceQueryKey(workspaceId, "documents", "backlinks", pageId),
  versions: (workspaceId: string, pageId: string) =>
    workspaceQueryKey(workspaceId, "documents", "versions", pageId),
  versionSnapshot: (workspaceId: string, pageId: string, versionId: string) =>
    workspaceQueryKey(
      workspaceId,
      "documents",
      "version-snapshot",
      pageId,
      versionId,
    ),
  templates: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "documents", "templates"),
  search: (workspaceId: string, query: string) =>
    workspaceQueryKey(workspaceId, "documents", "search", query),
  following: (workspaceId: string, pageId: string) =>
    workspaceQueryKey(workspaceId, "documents", "following", pageId),
} as const;
