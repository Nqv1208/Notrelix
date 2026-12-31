import type { Page, BreadcrumbItem } from "@notrelix/docs-core";
import type { PageDtoApi, BreadcrumbDtoApi } from "../dto";

export function mapPage(dto: PageDtoApi): Page {
  return {
    id: dto.id,
    workspaceId: dto.workspaceId,
    workspaceSlug: dto.workspaceId,
    title: dto.title,
    ...(dto.navTitle ? { navTitle: dto.navTitle } : {}),
    icon: dto.icon ?? null,
    coverUrl: dto.coverImage ?? null,
    coverColor: "var(--muted)",
    parentId: dto.parentId ?? null,
    position: 0,
    deadline: dto.deadline ?? null,
    status: dto.isArchived || dto.trashedAt ? "archived" : "active",
    isPublished: Boolean(dto.publishedAt),
    isShared: false,
    tags: [],
    authorId: "",
    lastEditedById: "",
    lastEditedAt: dto.updatedAt ?? dto.createdAt,
    createdAt: dto.createdAt,
    updatedAt: dto.updatedAt ?? dto.createdAt,
    collaboratorIds: [],
    metadata: {
      version: 1,
      lockOwnerId: null,
      activeUserIds: dto.activeUserIds ?? [],
      lastSyncedAt: dto.updatedAt ?? dto.createdAt,
      realtimeChannel: `page:${dto.id}`,
      aiSummaryStatus: "idle",
    },
    linkedTaskIds: [],
    linkedBoardIds: [],
    version:
      typeof dto.version === "number" && dto.version > 0 ? dto.version : null,
    spaceId: dto.spaceId ?? null,
    ...(typeof dto.canEdit === "boolean" ? { canEdit: dto.canEdit } : {}),
    ...(dto.editMode === "live" ? { editMode: "live" as const } : {}),
    ...(dto.trashedAt ? { trashedAt: dto.trashedAt } : {}),
    ...(typeof dto.canRestore === "boolean"
      ? { canRestore: dto.canRestore }
      : {}),
    people: dto.people ?? [],
  };
}

export function mapBreadcrumb(dto: BreadcrumbDtoApi): BreadcrumbItem {
  if (dto.unavailable || !dto.id)
    return { id: "", title: "", icon: null, unavailable: true };
  return {
    id: dto.id,
    title: dto.title ?? "",
    icon: dto.icon ?? null,
  };
}
