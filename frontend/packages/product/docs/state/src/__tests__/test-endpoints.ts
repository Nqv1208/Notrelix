import type { PageApiEndpoints } from "../api/page.api";

/** The Documents endpoints the unit tests call, as the contracts name them. */
export const testEndpoints: PageApiEndpoints = {
  pages: {
    list: (workspaceId) => `/workspaces/${workspaceId}/pages`,
    detail: (pageId) => `/pages/${pageId}`,
    duplicate: (workspaceId, pageId) =>
      `/workspaces/${workspaceId}/pages/${pageId}/duplicate`,
    breadcrumb: (pageId) => `/pages/${pageId}/breadcrumb`,
    blocks: (pageId) => `/pages/${pageId}/blocks`,
    comments: (pageId) => `/pages/${pageId}/comments`,
    commentsPage: (pageId) => `/pages/${pageId}/comments/page`,
    activity: (pageId) => `/pages/${pageId}/activity`,
    search: (workspaceId) => `/workspaces/${workspaceId}/pages/search`,
    move: (pageId) => `/pages/${pageId}/move`,
    moveToSpace: (pageId) => `/pages/${pageId}/move-to-space`,
    archive: (pageId) => `/pages/${pageId}/archive`,
    restore: (pageId) => `/pages/${pageId}/restore`,
    trash: (workspaceId) => `/workspaces/${workspaceId}/pages/trash`,
    backlinks: (pageId) => `/pages/${pageId}/backlinks`,
    versions: (pageId) => `/pages/${pageId}/versions`,
    version: (pageId, versionId) => `/pages/${pageId}/versions/${versionId}`,
    restoreVersion: (pageId, versionId) =>
      `/pages/${pageId}/versions/${versionId}/restore`,
    following: (pageId) => `/pages/${pageId}/following`,
    readState: (pageId) => `/pages/${pageId}/read-state`,
  },
  pageTemplates: {
    list: (workspaceId) => `/workspaces/${workspaceId}/page-templates`,
    createPage: (workspaceId, templateId) =>
      `/workspaces/${workspaceId}/page-templates/${templateId}/pages`,
    detail: (workspaceId, templateId) =>
      `/workspaces/${workspaceId}/page-templates/${templateId}`,
    archive: (workspaceId, templateId) =>
      `/workspaces/${workspaceId}/page-templates/${templateId}/archive`,
  },
  resourcePermissions: {
    list: (kind, id) => `/resources/${kind}/${id}/permissions`,
  },
  shareLinks: {
    forResource: (kind, id) => `/resources/${kind}/${id}/share-links`,
    detail: (kind, id, linkId) =>
      `/resources/${kind}/${id}/share-links/${linkId}`,
    rotate: (kind, id, linkId) =>
      `/resources/${kind}/${id}/share-links/${linkId}/rotate`,
  },
  publicPages: {
    detail: (token) => `/public/pages/${token}`,
  },
  blocks: {
    detail: (pageId, blockId) => `/pages/${pageId}/blocks/${blockId}`,
    reorder: "/blocks/reorder",
    batch: (pageId) => `/pages/${pageId}/blocks/batch`,
  },
  pageAttachments: {
    list: (pageId) => `/pages/${pageId}/attachments`,
    files: (pageId) => `/pages/${pageId}/attachments/files`,
    content: (pageId, id) => `/pages/${pageId}/attachments/${id}/content`,
    detail: (pageId, id) => `/pages/${pageId}/attachments/${id}`,
  },
  comments: {
    detail: (commentId) => `/comments/${commentId}`,
    resolve: (commentId) => `/comments/${commentId}/resolve`,
    reopen: (commentId) => `/comments/${commentId}/reopen`,
    restore: (commentId) => `/comments/${commentId}/restore`,
  },
  boardItems: {
    create: (boardId) => `/boards/${boardId}/items`,
    linkPage: (itemId) => `/board-items/${itemId}/link-page`,
  },
};
