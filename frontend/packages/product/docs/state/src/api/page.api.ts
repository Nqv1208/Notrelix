import type {
  DuplicatedPage,
  Page,
  CreatePagePayload,
  MovePagePayload,
  MovePageToSpacePayload,
  UpdatePagePayload,
  PageDetail,
} from "@notrelix/docs-core";
import type {
  PageDtoApi,
  BreadcrumbDtoApi,
  DuplicatedPageDtoApi,
  TrashPageDtoApi,
} from "../dto";
import { mapPage, mapBreadcrumb } from "../model/page.mapper";
import { readAllCursorPages } from "./read-all-pages";

/** Per-request options the Docs adapters use (a subset of the client's). */
export interface DocsRequestOptions {
  /** The caller shows the failure itself (a dialog), not the global toast. */
  readonly skipGlobalErrorToast?: boolean;
  /** One per user action; the same key only to retry that action. */
  readonly idempotencyKey?: string;
}

/** One cursor page of the trash. */
export interface TrashPage {
  readonly pages: Page[];
  /** Sent back to read the next page; `null` on the last one. */
  readonly nextCursor: string | null;
}

/** What a multipart upload reports while it runs. */
export interface DocsUploadProgress {
  readonly loaded: number;
  readonly total: number;
}

export interface DocsUploadOptions {
  /** One per user action; the same key only to retry that action. */
  readonly idempotencyKey: string;
  readonly signal?: AbortSignal;
  readonly onProgress?: (progress: DocsUploadProgress) => void;
}

/** The file transport a page's attachments need beyond JSON requests. */
export interface DocsFileClient {
  /** `multipart/form-data` upload; answers the parsed body. */
  upload<T>(
    url: string,
    form: FormData,
    options: DocsUploadOptions,
  ): Promise<T>;
  /** The bytes of a file, read with the session. */
  getBlob(url: string): Promise<Blob>;
}

export interface DocsApiClient {
  get<T>(url: string, options?: DocsRequestOptions): Promise<T>;
  post<T>(url: string, body: unknown, options?: DocsRequestOptions): Promise<T>;
  patch<T>(
    url: string,
    body: unknown,
    options?: DocsRequestOptions,
  ): Promise<T>;
  delete<T>(url: string, options?: DocsRequestOptions): Promise<T>;
  /** Following a page and reacting to a comment are PUTs; a client without it can do neither. */
  put?<T>(url: string, body: unknown, options?: DocsRequestOptions): Promise<T>;
}

export interface PageApiEndpoints {
  pages: {
    list: (workspaceId: string) => string;
    detail: (pageId: string) => string;
    duplicate: (workspaceId: string, pageId: string) => string;
    breadcrumb: (pageId: string) => string;
    blocks: (pageId: string) => string;
    comments: (pageId: string) => string;
    commentsPage: (pageId: string) => string;
    activity: (pageId: string) => string;
    search: (workspaceId: string) => string;
    move: (pageId: string) => string;
    moveToSpace: (pageId: string) => string;
    archive: (pageId: string) => string;
    restore: (pageId: string) => string;
    trash: (workspaceId: string) => string;
    backlinks: (pageId: string) => string;
    linkedItems?: (pageId: string) => string;
    versions: (pageId: string) => string;
    version: (pageId: string, versionId: string) => string;
    restoreVersion: (pageId: string, versionId: string) => string;
    following: (pageId: string) => string;
    readState: (pageId: string) => string;
  };
  pageTemplates: {
    list: (workspaceId: string) => string;
    createPage: (workspaceId: string, templateId: string) => string;
    detail: (workspaceId: string, templateId: string) => string;
    archive: (workspaceId: string, templateId: string) => string;
  };
  resourcePermissions: {
    list: (resourceKind: string, resourceId: string) => string;
  };
  shareLinks: {
    forResource: (resourceKind: string, resourceId: string) => string;
    detail: (
      resourceKind: string,
      resourceId: string,
      linkId: string,
    ) => string;
    rotate: (
      resourceKind: string,
      resourceId: string,
      linkId: string,
    ) => string;
  };
  publicPages: {
    detail: (linkToken: string) => string;
  };
  pageAttachments: {
    list: (pageId: string) => string;
    files: (pageId: string) => string;
    content: (pageId: string, attachmentId: string) => string;
    detail: (pageId: string, attachmentId: string) => string;
  };
  blocks: {
    detail: (pageId: string, blockId: string) => string;
    reorder: string;
    batch: (pageId: string) => string;
  };
  comments: {
    detail: (commentId: string) => string;
    resolve: (commentId: string) => string;
    reopen: (commentId: string) => string;
    restore: (commentId: string) => string;
  };
  /** Work Management reads and writes a page turns a checklist line into. */
  boardItems: {
    create: (boardId: string) => string;
    linkPage: (itemId: string) => string;
  };
}

export function createPageApi(api: DocsApiClient, endpoints: PageApiEndpoints) {
  return {
    /**
     * `Documents.Pages.ListWorkspacePages`, read to the end one cursor page (at
     * most 200) at a time. The server answers in id order, so the list is sorted
     * by title here, the order the tree and the pickers show.
     */
    async getList(workspaceId: string): Promise<Page[]> {
      const pages = await readAllCursorPages<PageDtoApi>(
        api,
        endpoints.pages.list(workspaceId),
      );
      return pages.map(mapPage).sort((a, b) => a.title.localeCompare(b.title));
    },

    async getDetail(pageId: string): Promise<PageDetail> {
      const [page, breadcrumb] = await Promise.all([
        api.get<PageDtoApi>(endpoints.pages.detail(pageId)),
        api.get<BreadcrumbDtoApi[]>(endpoints.pages.breadcrumb(pageId)),
      ]);
      return {
        ...mapPage(page),
        blocks: [],
        breadcrumb: breadcrumb.map(mapBreadcrumb),
        collaborators: [],
        linkedTasks: [],
        linkedBoards: [],
      };
    },

    async create(payload: CreatePagePayload): Promise<PageDetail> {
      const id = await api.post<string>(
        endpoints.pages.list(payload.workspaceId),
        {
          title: payload.title,
          parentId: payload.parentId,
          // A nested page follows its parent's Space; the server refuses both together.
          ...(payload.spaceId && !payload.parentId
            ? { spaceId: payload.spaceId }
            : {}),
        },
        { idempotencyKey: payload.idempotencyKey },
      );
      return this.getDetail(id);
    },

    /**
     * `Documents.Pages.UpdatePage` renames and/or sets the icon (a blank icon
     * restores the default), guarded by the page version the editor read: a
     * stale `expectedVersion` answers 412 and changes nothing. The cover is
     * not stored yet.
     */
    async update(
      pageId: string,
      payload: UpdatePagePayload,
    ): Promise<PageDetail> {
      if (
        (payload.title === undefined && payload.icon === undefined) ||
        !payload.expectedVersion
      )
        throw new Error(
          "An update needs a title or an icon and the page version.",
        );
      await api.patch<void>(endpoints.pages.detail(pageId), {
        ...(payload.title !== undefined ? { title: payload.title } : {}),
        ...(payload.icon !== undefined ? { icon: payload.icon ?? "" } : {}),
        expectedVersion: payload.expectedVersion,
      });
      return this.getDetail(pageId);
    },

    /**
     * `Documents.Pages.DuplicatePage`: one page, not its subpages, in one
     * server command; one key per call so a retry of the call returns the same copy.
     */
    async duplicate(
      workspaceId: string,
      pageId: string,
      title?: string,
    ): Promise<DuplicatedPage> {
      const dto = await api.post<DuplicatedPageDtoApi>(
        endpoints.pages.duplicate(workspaceId, pageId),
        title ? { title } : {},
        {
          skipGlobalErrorToast: true,
          idempotencyKey: globalThis.crypto.randomUUID(),
        },
      );
      return { pageId: dto.pageId, droppedBlockCount: dto.droppedBlockCount };
    },

    /** `Documents.Pages.ArchivePage`: moves the page to the trash. */
    async archive(pageId: string): Promise<void> {
      await api.post<void>(endpoints.pages.archive(pageId), {});
    },

    /** `Documents.Pages.RestorePage`: brings a trashed page back. */
    async restore(pageId: string): Promise<void> {
      await api.post<void>(endpoints.pages.restore(pageId), {});
    },

    /**
     * `Documents.Pages.ListTrashedPages`: one cursor page of the pages the
     * caller may restore or delete, newest change first.
     */
    async getTrash(workspaceId: string, cursor?: string): Promise<TrashPage> {
      const url = endpoints.pages.trash(workspaceId);
      const body = await api.get<TrashPageDtoApi>(
        cursor ? `${url}?cursor=${encodeURIComponent(cursor)}` : url,
      );
      return {
        pages: (body.items ?? []).map(mapPage),
        nextCursor: body.nextCursor ?? null,
      };
    },

    /** `Documents.Pages.DeletePage`: removes a trashed page for good. */
    async delete(pageId: string): Promise<void> {
      await api.delete<void>(endpoints.pages.detail(pageId));
    },

    /**
     * `Documents.Pages.Move`: the page and its subtree go under another page
     * (or to the top of the Space); a stale `expectedVersion` is a 412 and
     * moves nothing, a cycle or a nesting beyond 10 levels is a 400.
     */
    async move(payload: MovePagePayload): Promise<void> {
      await api.post<void>(
        endpoints.pages.move(payload.pageId),
        {
          parentId: payload.parentId,
          expectedVersion: payload.expectedVersion,
        },
        { skipGlobalErrorToast: true },
      );
    },

    /**
     * `Documents.Pages.MoveToSpace` (GOV-028): authorized on the page and on
     * the target Space; a stale `expectedVersion` is a 412 and moves nothing.
     */
    async moveToSpace(payload: MovePageToSpacePayload): Promise<void> {
      await api.post<void>(
        endpoints.pages.moveToSpace(payload.pageId),
        { spaceId: payload.spaceId, expectedVersion: payload.expectedVersion },
        { skipGlobalErrorToast: true },
      );
    },
  };
}
