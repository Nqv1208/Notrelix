/**
 * The member's work feed as the Work Management producer serves it: the My work
 * and Home reads mapped into the DTOs both hosts draw. Pure (no React, no
 * runtime), so the web and the native app read the feed the same way.
 */
import type { OperationResponse } from "@notrelix/contracts";
import { workspaceQueryKey } from "@notrelix/query";
import { priorityFromOptionName } from "@notrelix/work-management-core";
import type { WorkBucket } from "./work-feed-item-writes";

// ─── DTOs ───────────────────────────────────────────────────────────────────

export type WorkBucketDto = WorkBucket;
export type WorkPriorityDto = "urgent" | "high" | "medium" | "low";

export interface PersonDto {
  readonly id: string;
  readonly name: string;
}

export interface StatusDto {
  readonly optionId: string;
  readonly label: string;
  readonly bucket: WorkBucketDto;
}

export type MyWorkRelationDto = "assigned" | "following" | "approver";

export interface MyWorkItemExtDto {
  readonly id: string;
  readonly boardId: string;
  readonly groupId: string;
  readonly key: string | null;
  readonly name: string;
  readonly dueAt: string | null;
  readonly startedAt: string | null;
  readonly updatedAt: string | null;
  readonly version: number;
  readonly status: StatusDto | null;
  readonly priority: WorkPriorityDto | null;
  readonly relations: readonly MyWorkRelationDto[];
  readonly assignee: PersonDto | null;
  readonly approval: {
    readonly requestId: string;
    readonly requestedBy: PersonDto;
    readonly requestedAt: string;
  } | null;
  readonly completedAt: string | null;
}

export interface MyWorkWaitingDto {
  readonly itemId: string;
  readonly boardId: string;
  readonly key: string | null;
  readonly title: string;
  readonly owner: PersonDto;
  readonly dueAt: string | null;
  readonly note: string;
  readonly lastRemindedAt: string | null;
}

export interface MyWorkExtendedDto {
  readonly items: readonly MyWorkItemExtDto[];
  readonly done: readonly MyWorkItemExtDto[];
  readonly waiting: readonly MyWorkWaitingDto[];
  readonly departments: Readonly<Record<string, string | null>>;
}

export interface HomeReplyDto {
  readonly id: string;
  readonly kind: "approval" | "mention";
  readonly actor: PersonDto;
  readonly createdAt: string;
  readonly text: string;
  readonly target: {
    readonly kind: "item" | "doc";
    readonly id: string;
    readonly boardId: string | null;
    readonly key: string | null;
    readonly title: string | null;
  };
}

export interface CalendarEventDto {
  readonly id: string;
  readonly title: string;
  readonly startsAt: string;
  readonly endsAt: string;
  readonly place: string | null;
  readonly attendeeCount: number | null;
}

export interface HomeFeedDto {
  readonly replies: readonly HomeReplyDto[];
  readonly events: readonly CalendarEventDto[];
  readonly summary: {
    readonly approvalsPending: number;
    readonly mentionsUnread: number;
  };
}

// ─── Generated contract → DTOs ──────────────────────────────────────────────

export type MyWorkExtendedResponse = OperationResponse<
  "WorkManagement.BoardItems.GetMyWorkExtended",
  200
>;
export type HomeFeedResponse = OperationResponse<
  "WorkManagement.BoardItems.GetHomeFeed",
  200
>;

const BUCKETS: ReadonlySet<string> = new Set([
  "todo",
  "doing",
  "review",
  "done",
]);

export function toPerson(
  raw: { id?: string; name?: string | null } | null | undefined,
): PersonDto | null {
  return raw?.id ? { id: raw.id, name: raw.name ?? "" } : null;
}

function toExtItem(
  raw: NonNullable<MyWorkExtendedResponse["items"]>[number],
): MyWorkItemExtDto | null {
  if (!raw.id || !raw.boardId) return null;
  const status = raw.status;
  const priority = raw.priority
    ? (priorityFromOptionName(raw.priority.label) ?? null)
    : null;
  const requestedBy = toPerson(raw.approval?.requestedBy);
  return {
    id: raw.id,
    boardId: raw.boardId,
    groupId: raw.groupId ?? "",
    key: raw.key ?? null,
    name: raw.name ?? "",
    dueAt: raw.dueAt ?? null,
    startedAt: raw.startedAt ?? null,
    updatedAt: raw.updatedAt ?? null,
    version: raw.version ?? 0,
    status:
      status?.optionId && status.bucket && BUCKETS.has(status.bucket)
        ? {
            optionId: status.optionId,
            label: status.label ?? "",
            bucket: status.bucket as WorkBucketDto,
          }
        : null,
    priority,
    relations: (raw.relations ?? []).filter(
      (r): r is MyWorkRelationDto =>
        r === "assigned" || r === "following" || r === "approver",
    ),
    assignee: toPerson(raw.assignee),
    approval:
      requestedBy && raw.approval?.requestId && raw.approval.requestedAt
        ? {
            requestId: raw.approval.requestId,
            requestedBy,
            requestedAt: raw.approval.requestedAt,
          }
        : null,
    completedAt: raw.completedAt ?? null,
  };
}

export function toMyWorkExtended(
  dto: MyWorkExtendedResponse | null,
): MyWorkExtendedDto {
  const items = (list: MyWorkExtendedResponse["items"]) =>
    (list ?? []).flatMap((raw) => toExtItem(raw) ?? []);
  const departments: Record<string, string | null> = {};
  for (const [boardId, departmentId] of Object.entries(
    dto?.departments ?? {},
  )) {
    departments[boardId] = departmentId;
  }
  return {
    items: items(dto?.items),
    done: items(dto?.done),
    waiting: (dto?.waiting ?? []).flatMap((raw) => {
      const owner = toPerson(raw.owner);
      return raw.itemId && raw.boardId && owner
        ? [
            {
              itemId: raw.itemId,
              boardId: raw.boardId,
              key: raw.key ?? null,
              title: raw.title ?? "",
              owner,
              dueAt: raw.dueAt ?? null,
              // The real waiting-on read carries no note yet.
              note: "",
              lastRemindedAt: raw.lastRemindedAt ?? null,
            },
          ]
        : [];
    }),
    departments,
  };
}

export function toHomeFeed(dto: HomeFeedResponse | null): HomeFeedDto {
  return {
    replies: (dto?.replies ?? []).flatMap((raw) => {
      const actor = toPerson(raw.actor);
      const target = raw.target;
      if (!raw.id || !actor || !raw.createdAt || !target?.id) return [];
      const reply: HomeReplyDto = {
        id: raw.id,
        kind: raw.kind === "approval" ? "approval" : "mention",
        actor,
        createdAt: raw.createdAt,
        text: raw.text ?? "",
        target: {
          kind: target.kind === "doc" ? "doc" : "item",
          id: target.id,
          boardId: target.boardId ?? null,
          key: target.key ?? null,
          title: target.title ?? null,
        },
      };
      return [reply];
    }),
    events: (dto?.events ?? []).flatMap((raw) =>
      raw.id && raw.startsAt && raw.endsAt
        ? [
            {
              id: raw.id,
              title: raw.title ?? "",
              startsAt: raw.startsAt,
              endsAt: raw.endsAt,
              place: raw.place ?? null,
              attendeeCount: raw.attendeeCount ?? null,
            },
          ]
        : [],
    ),
    summary: {
      approvalsPending: dto?.summary?.approvalsPending ?? 0,
      mentionsUnread: dto?.summary?.mentionsUnread ?? 0,
    },
  };
}

// ─── Paths and keys ─────────────────────────────────────────────────────────

export const myWorkExtendedPath = (workspaceId: string) =>
  `/workspaces/${workspaceId}/my-work/extended`;
export const homeFeedPath = (workspaceId: string) =>
  `/workspaces/${workspaceId}/home/feed`;
export const myWorkExtendedKey = (workspaceId: string) =>
  workspaceQueryKey(workspaceId, "work-management", "my-work-extended");
export const homeFeedKey = (workspaceId: string) =>
  workspaceQueryKey(workspaceId, "workspace-feed", "home");
