import type { NotrelixClient } from "@notrelix/contracts";
import { endpoints } from "@notrelix/contracts";
import type { OperationResponse } from "@notrelix/contracts";
import { personInitials } from "@notrelix/work-management-core";

/** A Documents page linked to an item that the caller may open. */
export interface LinkedPageDto {
  readonly pageId: string;
  readonly title: string;
  readonly linkedAt: string;
}

/** The linked pages the caller sees, and how many more are linked that they may not see. */
export interface LinkedPagesDto {
  readonly pages: readonly LinkedPageDto[];
  readonly hiddenCount: number;
}

/**
 * The linked pages as the item shows them. Only a page the server names (an id
 * and a title) is listed; a page the caller may not read arrives only as a count
 * and is never given a title here, so the item shows it as an unavailable row.
 */
export function toLinkedPages(
  dto:
    | OperationResponse<"WorkManagement.BoardItems.ListLinkedPages">
    | null
    | undefined,
): LinkedPagesDto {
  const pages = (dto?.pages ?? []).flatMap((page): LinkedPageDto[] =>
    page.pageId
      ? [
          {
            pageId: page.pageId,
            title: page.title ?? "",
            linkedAt: page.linkedAt ?? "",
          },
        ]
      : [],
  );
  const hidden = dto?.hiddenCount ?? 0;
  return {
    pages,
    hiddenCount: Number.isFinite(hidden) && hidden > 0 ? Math.floor(hidden) : 0,
  };
}

/** How one calendar binding holds the item; the conflict is what the provider copy holds while it differs from Notrelix. */
export interface ItemCalendarLinkDto {
  readonly integrationId: string;
  /** The provider's id of the calendar the binding reads and writes. */
  readonly calendarId: string | null;
  readonly direction: "Push" | "Pull" | "Both";
  /** The binding holds the item; false when it is only offered (it takes pushes and has no event for the item). */
  readonly linked: boolean;
  /** The provider removed the event; the item and the link stay. */
  readonly providerDeleted: boolean;
  readonly conflict: {
    readonly providerTitle: string | null;
    readonly providerDueDate: string | null;
    readonly detectedAt: string;
  } | null;
}

type CalendarLinksResponse =
  OperationResponse<"Integrations.Calendar.ListItemLinks">;

/** The links as the item shows them. A wire row without a binding id is dropped. */
export function toItemCalendarLinks(
  dto: CalendarLinksResponse | null | undefined,
): ItemCalendarLinkDto[] {
  return (dto ?? []).flatMap((wire): ItemCalendarLinkDto[] =>
    wire.integrationId
      ? [
          {
            integrationId: wire.integrationId,
            calendarId: wire.calendarId ?? null,
            linked: wire.linked === true,
            direction:
              wire.syncDirection === "Push" || wire.syncDirection === "Pull"
                ? wire.syncDirection
                : "Both",
            providerDeleted: wire.providerDeleted === true,
            conflict: wire.conflict?.detectedAt
              ? {
                  providerTitle: wire.conflict.providerTitle ?? null,
                  providerDueDate: wire.conflict.providerDueDate ?? null,
                  detectedAt: wire.conflict.detectedAt,
                }
              : null,
          },
        ]
      : [],
  );
}

/** What a reminder reached: who, how many, and when the next one is possible. */
export interface RemindResultDto {
  readonly recipients: number;
  readonly nextRemindAt: string;
}

type RemindResponse =
  OperationResponse<"WorkManagement.BoardItems.RemindOwners">;

type FollowingResponse =
  OperationResponse<"Collaboration.Watchers.GetBoardItemFollowing">;
type LinkedPagesResponse =
  OperationResponse<"WorkManagement.BoardItems.ListLinkedPages">;

/** The error code the server answers when the 24 hour reminder limit is hit. */
export const REMIND_TOO_SOON_CODE = "work.item.remind-too-soon";

/** A member of the workspace (`Workspaces.Members.ListMembers`). */
interface WorkspaceMember {
  readonly userId?: string;
  readonly name?: string | null;
  readonly status?: string | null;
}

/** One page of `Workspaces.Members.ListMembers`. */
interface WorkspaceMembersPage {
  readonly items?: readonly WorkspaceMember[] | null;
  readonly nextCursor?: string | null;
}

/** The most the producer returns per page, and a guard against a cursor that never ends (20,000 people). */
const MEMBERS_PAGE_SIZE = 200;
const MAX_MEMBER_PAGES = 100;
/** The most Documents pages the server gives in one answer. */
const PAGES_PAGE_SIZE = 200;

/** A person who can see the board (`WorkManagement.Boards.GetPeople`): name and level, never an email. */
interface BoardPersonWire {
  readonly userId: string;
  readonly name?: string | null;
  readonly level?: string | null;
}

/** A member of the board (`WorkManagement.Boards.GetOverview`). */
interface BoardMember {
  readonly userId?: string;
  readonly name?: string | null;
  readonly role?: string | null;
}

/** A read the server refused to this person (a Workspace Guest may not list the workspace members). */
function isRefusedRead(error: unknown): boolean {
  if (typeof error !== "object" || error === null) return false;
  const { kind, status } = error as { kind?: unknown; status?: unknown };
  return (
    kind === "forbidden" ||
    kind === "not_found" ||
    status === 403 ||
    status === 404
  );
}

/** What a board role lets the person do, or null for a role this page does not know. */
function boardLevel(
  role: string | null | undefined,
): PeopleDirectoryDto["people"][number]["level"] {
  const name = (role ?? "").trim().toLowerCase();
  return name === "manager" ||
    name === "editor" ||
    name === "commenter" ||
    name === "viewer"
    ? name
    : null;
}

/**
 * Item sheet reads and writes beyond the generated contract (gap
 * `CTR-GAP-WS-ITEM-SHEET`, see docs/superpowers/be-blockers-2026-10.md,
 * "BE requirement from FE: Board/Kanban"): the child items of an item and
 * whether the member follows it. Follow and reopen share the My work gap
 * (`CTR-GAP-WS-MYWORK-EXT`).
 */
export interface ItemChildItemDto {
  readonly id: string;
  readonly key: string | null;
  readonly title: string;
  readonly done: boolean;
  readonly dueAt: string | null;
  readonly assignee: {
    readonly id: string;
    readonly userId: string;
    readonly name: string;
    readonly initials: string;
  } | null;
  /** The version the list showed; ticking the child names it. */
  readonly version: number | null;
}

/** A child item as `WorkManagement.BoardItems.ListChildren` sends it. */
interface ChildItemWire {
  readonly id: string;
  readonly key?: string | null;
  readonly title: string;
  readonly done?: boolean;
  readonly dueAt?: string | null;
  readonly assigneeUserId?: string | null;
  readonly assigneeName?: string | null;
  readonly version?: number | null;
}

function toChildItem(wire: ChildItemWire): ItemChildItemDto {
  const name = wire.assigneeName ?? "";
  return {
    id: wire.id,
    key: wire.key ?? null,
    title: wire.title,
    done: wire.done === true,
    dueAt: wire.dueAt ?? null,
    version: wire.version ?? null,
    assignee: wire.assigneeUserId
      ? {
          id: wire.assigneeUserId,
          userId: wire.assigneeUserId,
          name,
          initials: personInitials(name),
        }
      : null,
  };
}

/** A phase or a milestone of a board (gap `CTR-GAP-WM-PLAN-ITEMS`). */
export interface BoardPlanItemDto {
  readonly id: string;
  readonly kind: "phase" | "milestone";
  readonly title: string;
  /** First and last Hanoi day "yyyy-MM-dd"; equal for a milestone. */
  readonly startDay: string;
  readonly endDay: string;
  readonly category: "todo" | "doing" | "review" | "done";
  /** The board group the Timeline lists it in. */
  readonly groupId: string;
  /** Completion, 0 to 100. */
  readonly percent: number;
  /** Row of the item among its group's rows (0 = first). */
  readonly index: number;
}

/** The plan of a board: markers, finish-to-start links and completions. */
export interface BoardPlanDto {
  readonly items: readonly BoardPlanItemDto[];
  /** `to` waits for `from`; ids of items or plan items. */
  readonly links: readonly { readonly from: string; readonly to: string }[];
  /** Completion of items whose progress is not their child items' share. */
  readonly percents: Readonly<Record<string, number>>;
  /** Group id by item id, where the plan lists an item outside its own group. */
  readonly groups: Readonly<Record<string, string>>;
}

/** A link between two items as the Detail page groups them (gap `CTR-GAP-WM-ITEM-DETAIL`). */
export interface ItemLinkDto {
  readonly id: string;
  /** "blocked-by": this item waits for it; "blocks": it waits for this item. */
  readonly relation: "blocked-by" | "blocks" | "related";
  readonly item: {
    readonly id: string;
    readonly key: string | null;
    readonly title: string;
    readonly statusName: string | null;
    readonly statusCategory: "todo" | "in_progress" | "review" | "done" | null;
    /** An archived item stays linked and says so. */
    readonly isArchived?: boolean;
    /** Its first assignee, when it has one. */
    readonly assigneeId?: string | null;
    readonly assigneeName?: string | null;
  };
}

/** Who follows an item (`Collaboration.Watchers.GetBoardItemFollowing`). */
export interface ItemFollowingDto {
  readonly following: boolean;
  readonly followers: readonly { userId: string; name: string }[];
}

/**
 * An approval asked about an item (`WorkManagement.Approvals.ListForItem`): who was asked and what they
 * answered. The status is the one of the request: pending until the named person decides.
 */
export interface ItemApprovalDto {
  readonly id: string;
  readonly status: "pending" | "approved" | "rejected" | "cancelled";
  readonly requestedByUserId: string;
  readonly approverUserId: string | null;
  readonly note: string | null;
  readonly requestedAt: string;
  readonly decidedAt: string | null;
  /** The approver's comment with the decision. */
  readonly decisionNote: string | null;
  /** The request's version, sent back as the expected version when it is cancelled. */
  readonly version: number;
  /** The rejected or cancelled request this one asks again; null for a first request. */
  readonly previousRequestId: string | null;
}

type ApprovalsResponse =
  OperationResponse<"WorkManagement.Approvals.ListForItem">;
type LinksResponse = OperationResponse<"WorkManagement.BoardItems.ListLinks">;

const isLinkRelation = (
  relation: string | null | undefined,
): relation is ItemLinkDto["relation"] =>
  relation === "blocked-by" || relation === "blocks" || relation === "related";

interface ItemApprovalWire {
  readonly id: string;
  readonly status?: string | null;
  readonly description?: string | null;
  readonly requestedByUserId: string;
  readonly createdAt: string;
  readonly version: number;
  readonly previousRequestId?: string | null;
  readonly steps?:
    | readonly {
        readonly approverUserId?: string | null;
        readonly decidedAt?: string | null;
        readonly note?: string | null;
      }[]
    | null;
}

function toItemApproval(wire: ItemApprovalWire): ItemApprovalDto {
  const status = (wire.status ?? "").toLowerCase();
  const step = wire.steps?.[0];
  return {
    id: wire.id,
    status:
      status === "approved" || status === "rejected" || status === "cancelled"
        ? status
        : "pending",
    requestedByUserId: wire.requestedByUserId,
    approverUserId: step?.approverUserId ?? null,
    note: wire.description ?? null,
    requestedAt: wire.createdAt,
    decidedAt: step?.decidedAt ?? null,
    decisionNote: step?.note ?? null,
    version: wire.version,
    previousRequestId: wire.previousRequestId ?? null,
  };
}

/** Who completed or archived an item and when. */
export interface ItemLifecycleDto {
  readonly archived: { readonly at: string; readonly byName: string } | null;
  readonly completed: { readonly at: string; readonly byName: string } | null;
  /** The item version this read showed; reopen and restore name it. */
  readonly version: number | null;
}

/**
 * The people an item can name (gap `CTR-GAP-WM-ITEM-STATES`): each person's
 * department, open items on the board and whether they see the board; each
 * team with how many of its people see it.
 */
export interface PeopleDirectoryDto {
  readonly people: readonly {
    readonly userId: string;
    readonly name: string;
    readonly department: string | null;
    readonly openCount: number;
    readonly onBoard: boolean;
    /** What the person may do on the board; null when they do not see it. */
    readonly level: "viewer" | "commenter" | "editor" | "manager" | null;
  }[];
  readonly teams: readonly {
    readonly id: string;
    readonly name: string;
    readonly memberCount: number;
    /** Members who see the board, and who they are. */
    readonly viewableCount: number;
    readonly viewableUserIds: readonly string[];
  }[];
  /** The caller may invite a person who does not see the board. */
  readonly canInvite: boolean;
}

/** What `WorkManagement.BoardItems.MoveToBoard` could not carry to the other board. */
export interface MoveToBoardResultDto {
  readonly boardId: string;
  readonly groupId: string;
  readonly itemKey: string;
  readonly droppedFields: readonly string[];
  readonly droppedLabels: number;
  readonly droppedAssignees: number;
}

type TrashPage = OperationResponse<"WorkManagement.BoardItems.Trash">;
type ArchivedPage = OperationResponse<"WorkManagement.BoardItems.Archived">;

/** An item in a board's archive: who archived it and when, and how many sub-items come back with it. */
export interface BoardArchivedEntryDto {
  readonly id: string;
  readonly name: string;
  readonly itemKey: string | null;
  readonly groupId: string;
  readonly archivedAt: string;
  readonly archivedBy: string | null;
  readonly archivedByName: string | null;
  readonly subItemCount: number;
  readonly version: number;
}

/** An item in a board's trash: who deleted it and when, how many sub-items went with it, and the last day it can be restored. */
export interface BoardTrashEntryDto {
  readonly id: string;
  readonly name: string;
  readonly itemKey: string | null;
  readonly groupId: string;
  readonly deletedAt: string;
  readonly deletedBy: string | null;
  readonly deletedByName: string | null;
  readonly subItemCount: number;
  readonly restorableUntil: string;
}

/** One page of the archive or the trash: the rows, the cursor of the next page (null on the last) and the size of the whole list. */
export interface ListPage<Row> {
  readonly rows: readonly Row[];
  readonly nextCursor: string | null;
  readonly total: number;
}

/** The server's answers when a deleted item cannot be restored: past the 30 days, or the parent of a sub-item is still deleted. */
export const RESTORE_WINDOW_CLOSED_CODE =
  "work-management.item.restore-window-closed";
export const RESTORE_PARENT_DELETED_CODE =
  "work-management.item.restore-parent-deleted";

/** The version an item has after a lifecycle write, for the write that undoes it. */
export interface ItemVersionDto {
  readonly version?: number;
}
type VersionBody = { version?: number | null } | null | undefined;
const versionOf = (body: VersionBody): ItemVersionDto =>
  typeof body?.version === "number" ? { version: body.version } : {};

export function createItemExtrasApi(
  client: NotrelixClient,
  options: { readonly planProduced?: boolean } = {},
) {
  const { api } = client;
  const quiet = { skipGlobalErrorToast: true } as const;
  const key = () => crypto.randomUUID();
  // Every item write names the version the person saw; the caller takes it from the cache, none reads a fresh one.
  // A backend without a plan producer is not asked at all (`planProduced: false`) and gives the
  // dependencies from the items; one that answers 404 anyway is asked once.
  let planProduced = options.planProduced ?? true;
  return {
    async getPlan(boardId: string): Promise<BoardPlanDto> {
      let dto: Partial<BoardPlanDto> | null = null;
      if (planProduced) {
        try {
          dto = await api.get<Partial<BoardPlanDto> | null>(
            `/boards/${boardId}/plan-items`,
            quiet,
          );
        } catch (error) {
          const status = (error as { status?: number } | null)?.status;
          if (status !== 404) throw error;
          planProduced = false;
        }
      }
      // The real backend has no plan producer; the board's dependencies are read from the items.
      if (!planProduced) {
        const read = await api
          .get<{
            dependencies?: readonly { from: string; to: string }[];
          } | null>(`/boards/${boardId}/items/dependencies`, quiet)
          .catch((error: unknown) => {
            if ((error as { status?: number } | null)?.status === 404)
              return null;
            throw error;
          });
        dto = { links: read?.dependencies ?? [] };
      }
      return {
        items: dto?.items ?? [],
        links: dto?.links ?? [],
        percents: dto?.percents ?? {},
        groups: dto?.groups ?? {},
      };
    },
    async getChildItems(itemId: string): Promise<ItemChildItemDto[]> {
      const dto = await api.get<{ items?: ChildItemWire[] } | null>(
        `/board-items/${itemId}/child-items`,
      );
      return (dto?.items ?? []).map(toChildItem);
    },
    async getFollowing(itemId: string): Promise<ItemFollowingDto> {
      const dto = await api.get<FollowingResponse | null>(
        endpoints.boardItems.following(itemId),
      );
      return {
        following: dto?.following === true,
        followers: (dto?.followers ?? [])
          .filter((person) => Boolean(person.userId))
          .map((person) => ({
            userId: person.userId ?? "",
            name: person.name ?? "",
          })),
      };
    },
    async getApprovals(itemId: string): Promise<ItemApprovalDto[]> {
      const dto = await api.get<ApprovalsResponse | null>(
        endpoints.boardItems.approvalRequests(itemId),
      );
      return (dto ?? []).flatMap((wire) =>
        wire.id && wire.requestedByUserId && wire.createdAt
          ? [toItemApproval(wire as ItemApprovalWire)]
          : [],
      );
    },
    /** The named approver answers (`WorkManagement.Approvals.Decide`); the comment is optional. */
    async decideApproval(
      workspaceId: string,
      requestId: string,
      decision: "approve" | "reject",
      comment: string | null,
    ): Promise<void> {
      await api.post<void>(
        endpoints.approvals.decision(workspaceId, requestId),
        { decision, comment },
        { idempotencyKey: key(), ...quiet },
      );
    },
    /** The requester withdraws a pending request (`WorkManagement.Approvals.Cancel`). */
    async cancelApproval(
      requestId: string,
      expectedVersion: number,
    ): Promise<void> {
      await api.post<void>(
        endpoints.approvals.cancel(requestId),
        { expectedVersion },
        { idempotencyKey: key(), ...quiet },
      );
    },
    /** Asks a person to approve the item (`WorkManagement.Approvals.RequestForItem`). */
    async requestApproval(
      itemId: string,
      approverUserId: string,
      note: string | null,
    ): Promise<void> {
      await api.post<unknown>(
        endpoints.boardItems.approvalRequests(itemId),
        { approverUserId, note },
        { idempotencyKey: key(), ...quiet },
      );
    },
    async getLinks(itemId: string): Promise<ItemLinkDto[]> {
      const dto = await api.get<LinksResponse | null>(
        endpoints.boardItems.links(itemId),
      );
      return (dto?.links ?? []).flatMap((link) =>
        link.id && link.item?.id && isLinkRelation(link.relation)
          ? [
              {
                id: link.id,
                relation: link.relation,
                item: {
                  id: link.item.id,
                  key: link.item.key ?? null,
                  title: link.item.title ?? "",
                  statusName: link.item.statusName ?? null,
                  statusCategory: (link.item.statusCategory ??
                    null) as ItemLinkDto["item"]["statusCategory"],
                  isArchived: link.item.isArchived ?? false,
                  assigneeId: link.item.assigneeId ?? null,
                  assigneeName: link.item.assigneeName ?? null,
                },
              },
            ]
          : [],
      );
    },
    async addLink(
      itemId: string,
      link: { itemId: string; relation: ItemLinkDto["relation"] },
    ): Promise<void> {
      await api.post<void>(endpoints.boardItems.links(itemId), link, {
        idempotencyKey: key(),
        ...quiet,
      });
    },
    async removeLink(itemId: string, linkId: string): Promise<void> {
      await api.delete<void>(endpoints.boardItems.link(itemId, linkId), quiet);
    },
    /** Timeline dependency `from -> to`: `to` waits for `from`. */
    async addDependency(from: string, to: string): Promise<void> {
      await this.addLink(to, { itemId: from, relation: "blocked-by" });
    },
    /** Removes the dependency `from -> to`; false when it is already gone. */
    async removeDependency(from: string, to: string): Promise<boolean> {
      const links = await this.getLinks(to);
      const found = links.find(
        (link) => link.relation === "blocked-by" && link.item.id === from,
      );
      if (!found) return false;
      await this.removeLink(to, found.id);
      return true;
    },
    /**
     * `WorkManagement.BoardItems.CreateChild`: a sub-item under the parent, in the parent's group, with the
     * facts the create dialog collected. The answer names the new id and version so the follow-up writes chain.
     */
    async createChildItem(
      parentId: string,
      input: {
        readonly title: string;
        readonly descriptionMd?: string;
        readonly startDate?: string;
        readonly dueDate?: string;
      },
      options: { readonly idempotencyKey: string },
    ): Promise<{ id: string; version: number } | undefined> {
      const created = await api.post<
        { id?: string; version?: number } | null | undefined
      >(`/board-items/${parentId}/child-items`, input, {
        idempotencyKey: options.idempotencyKey,
      });
      return created?.id
        ? { id: created.id, version: created.version ?? 1 }
        : undefined;
    },
    /** Adds a child item (sub-item) under an item. */
    async addChildItem(itemId: string, title: string): Promise<void> {
      await api.post<void>(
        `/board-items/${itemId}/child-items`,
        { title },
        { idempotencyKey: key(), ...quiet },
      );
    },
    /**
     * Read from the item itself (`WorkManagement.BoardItems.Get`): whether it is
     * archived or completed, when and by whom.
     */
    async getLifecycle(itemId: string): Promise<ItemLifecycleDto> {
      const dto = await api.get<{
        isArchived?: boolean;
        archivedAt?: string | null;
        archivedByName?: string | null;
        completedAt?: string | null;
        completedByName?: string | null;
        updatedAt?: string | null;
        version?: number | null;
      } | null>(`/board-items/${itemId}`);
      return {
        version: dto?.version ?? null,
        archived: dto?.isArchived
          ? {
              at: dto.archivedAt ?? dto.updatedAt ?? "",
              byName: dto.archivedByName ?? "",
            }
          : null,
        completed: dto?.completedAt
          ? { at: dto.completedAt, byName: dto.completedByName ?? "" }
          : null,
      };
    },
    /**
     * `WorkManagement.BoardItems.Reopen`: a completed item returns to the status
     * it had before it was completed, else to the board's first open status.
     */
    async reopenItem(
      itemId: string,
      expectedVersion: number,
    ): Promise<ItemVersionDto> {
      return versionOf(
        await api.post<VersionBody>(
          `${endpoints.boardItems.reopen(itemId)}?expectedVersion=${expectedVersion}`,
          {},
          { idempotencyKey: key(), ...quiet },
        ),
      );
    },
    /** An archived item comes back with `WorkManagement.BoardItems.Unarchive`. */
    async restoreItem(
      itemId: string,
      expectedVersion: number,
    ): Promise<ItemVersionDto> {
      return versionOf(
        await api.post<VersionBody>(
          `${endpoints.boardItems.unarchive(itemId)}?expectedVersion=${expectedVersion}`,
          {},
          { idempotencyKey: key(), ...quiet },
        ),
      );
    },
    /**
     * The members of the workspace and which of them see the board, read from
     * the workspace members and the board itself. The producer has no
     * department, open-item count or team roll-up, so those stay empty;
     * adding a person to the board is the board's share dialog.
     */
    async getPeopleDirectory(
      boardId: string,
      workspaceId: string,
    ): Promise<PeopleDirectoryDto> {
      const readMembers = async (): Promise<WorkspaceMember[] | null> => {
        const rows: WorkspaceMember[] = [];
        let cursor: string | null = null;
        for (let pages = 0; pages < MAX_MEMBER_PAGES; pages += 1) {
          const query = new URLSearchParams({
            limit: String(MEMBERS_PAGE_SIZE),
          });
          if (cursor) query.set("cursor", cursor);
          let page: WorkspaceMembersPage | null;
          try {
            page = await api.get<WorkspaceMembersPage | null>(
              `${endpoints.workspaces.members(workspaceId)}?${query}`,
            );
          } catch (error) {
            // A Guest does not enumerate the workspace (GOV-009): the board's own members are the list.
            if (pages === 0 && isRefusedRead(error)) return null;
            throw error;
          }
          rows.push(...(page?.items ?? []));
          cursor = page?.nextCursor ?? null;
          if (!cursor) break;
        }
        return rows;
      };
      // A Guest may not list the workspace (GOV-009): the board's own people (members and grant holders,
      // names only) are the list, read without the workspace members or the full board (UC-WM-A23).
      let isGuest = false;
      try {
        const me = await api.get<{ role?: string | null } | null>(
          endpoints.workspaces.myMembership(workspaceId),
        );
        isGuest = (me?.role ?? "").trim().toLowerCase() === "guest";
      } catch {
        // The role is unknown: the members read below decides.
      }
      if (isGuest) {
        const rows =
          (await api.get<readonly BoardPersonWire[] | null>(
            endpoints.boards.people(boardId),
          )) ?? [];
        return {
          people: rows.map((row) => ({
            userId: row.userId,
            name: row.name ?? "",
            department: null,
            openCount: 0,
            onBoard: true,
            level: boardLevel(row.level),
          })),
          teams: [],
          canInvite: false,
        };
      }
      const [members, board] = await Promise.all([
        readMembers(),
        api.get<{ members?: BoardMember[] | null }>(
          endpoints.boards.full(boardId),
        ),
      ]);
      const onBoard = new Map(
        (board.members ?? []).map((member) => [
          member.userId ?? "",
          boardLevel(member.role),
        ]),
      );
      if (members === null)
        return {
          people: (board.members ?? [])
            .filter((member) => Boolean(member.userId))
            .map((member) => ({
              userId: member.userId ?? "",
              name: member.name ?? "",
              department: null,
              openCount: 0,
              onBoard: true,
              level: boardLevel(member.role),
            })),
          teams: [],
          canInvite: false,
        };
      return {
        people: members
          .filter((member) => member.status?.toLowerCase() !== "suspended")
          .map((member) => ({
            userId: member.userId ?? "",
            name: member.name ?? "",
            department: null,
            openCount: 0,
            onBoard: onBoard.has(member.userId ?? ""),
            level: onBoard.get(member.userId ?? "") ?? null,
          })),
        teams: [],
        canInvite: false,
      };
    },
    async setFollowing(itemId: string, following: boolean): Promise<void> {
      const options = { idempotencyKey: key(), ...quiet };
      if (following)
        await api.put<void>(
          endpoints.boardItems.following(itemId),
          undefined,
          options,
        );
      else
        await api.delete<void>(endpoints.boardItems.following(itemId), options);
    },
    /**
     * `WorkManagement.BoardItems.MoveToBoard`: the item lands in the target
     * group of the same name, else the board's default or first group, with
     * the target board's next key. The result names what could not carry over.
     */
    async moveToBoard(
      itemId: string,
      boardId: string,
      expectedVersion: number,
    ): Promise<MoveToBoardResultDto> {
      const result = await api.post<Partial<MoveToBoardResultDto>>(
        endpoints.boardItems.moveToBoard(itemId),
        { boardId, expectedVersion },
        { idempotencyKey: key(), ...quiet },
      );
      return {
        boardId: result?.boardId ?? boardId,
        groupId: result?.groupId ?? "",
        itemKey: result?.itemKey ?? "",
        droppedFields: result?.droppedFields ?? [],
        droppedLabels: result?.droppedLabels ?? 0,
        droppedAssignees: result?.droppedAssignees ?? 0,
      };
    },
    /** `WorkManagement.BoardItems.Trash`: items deleted from the board in the last 30 days, newest first, optionally narrowed by name or key, a page at a time. */
    async listTrash(
      boardId: string,
      search?: string,
      cursor?: string,
    ): Promise<ListPage<BoardTrashEntryDto>> {
      const query = new URLSearchParams();
      if (search?.trim()) query.set("q", search.trim());
      if (cursor) query.set("cursor", cursor);
      const text = query.toString();
      const page = await api.get<TrashPage | null>(
        `${endpoints.boardItems.trash(boardId)}${text ? `?${text}` : ""}`,
        quiet,
      );
      return {
        rows: (page?.items ?? []).map((row) => ({
          id: row.id ?? "",
          name: row.name ?? "",
          itemKey: row.itemKey ?? null,
          groupId: row.groupId ?? "",
          deletedAt: row.deletedAt ?? "",
          deletedBy: row.deletedBy ?? null,
          deletedByName: row.deletedByName ?? null,
          subItemCount: row.subItemCount ?? 0,
          restorableUntil: row.restorableUntil ?? "",
        })),
        nextCursor: page?.nextCursor ?? null,
        total: page?.total ?? 0,
      };
    },
    /** `WorkManagement.BoardItems.Archived`: the board's archived items, newest first, optionally narrowed by name or key, a page at a time. */
    async listArchived(
      boardId: string,
      search?: string,
      cursor?: string,
    ): Promise<ListPage<BoardArchivedEntryDto>> {
      const query = new URLSearchParams();
      if (search?.trim()) query.set("q", search.trim());
      if (cursor) query.set("cursor", cursor);
      const text = query.toString();
      const page = await api.get<ArchivedPage | null>(
        `${endpoints.boardItems.archived(boardId)}${text ? `?${text}` : ""}`,
        quiet,
      );
      return {
        rows: (page?.items ?? []).map((row) => ({
          id: row.id ?? "",
          name: row.name ?? "",
          itemKey: row.itemKey ?? null,
          groupId: row.groupId ?? "",
          archivedAt: row.archivedAt ?? "",
          archivedBy: row.archivedBy ?? null,
          archivedByName: row.archivedByName ?? null,
          subItemCount: row.subItemCount ?? 0,
          version: row.version ?? 0,
        })),
        nextCursor: page?.nextCursor ?? null,
        total: page?.total ?? 0,
      };
    },
    /** `WorkManagement.BoardItems.Restore`: a deleted item comes back from the trash. */
    async restoreDeleted(itemId: string): Promise<void> {
      await api.post<void>(
        endpoints.boardItems.restore(itemId),
        {},
        { idempotencyKey: key(), ...quiet },
      );
    },
    /**
     * `WorkManagement.BoardItems.RemindOwners`: everyone in charge except the
     * caller is told in their Inbox. At most one per item per caller per 24 hours;
     * the server answers 409 `work.item.remind-too-soon` after that.
     */
    async remindOwners(itemId: string): Promise<RemindResultDto> {
      const result = await api.post<RemindResponse | null>(
        endpoints.boardItems.remind(itemId),
        {},
        { idempotencyKey: key(), ...quiet },
      );
      return {
        recipients: result?.recipients ?? 0,
        nextRemindAt: result?.nextRemindAt ?? "",
      };
    },
    /** `WorkManagement.BoardItems.Complete`: marks the item done. */
    async completeItem(
      itemId: string,
      expectedVersion: number,
    ): Promise<ItemVersionDto> {
      return versionOf(
        await api.post<VersionBody>(
          `/board-items/${itemId}/complete`,
          { expectedVersion },
          { idempotencyKey: key(), ...quiet },
        ),
      );
    },
    /**
     * `Integrations.Calendar.ListItemLinks`: the calendar bindings that hold the item. Asked for Owner and Admin only
     * (the server asks the permission of the Calendar page), so a refusal reads as "no link", never as an error.
     */
    async getCalendarLinks(
      workspaceId: string,
      itemId: string,
    ): Promise<ItemCalendarLinkDto[]> {
      try {
        return toItemCalendarLinks(
          await api.get<CalendarLinksResponse | null>(
            endpoints.calendarItems.links(workspaceId, itemId),
            quiet,
          ),
        );
      } catch (error) {
        if (isRefusedRead(error)) return [];
        throw error;
      }
    },
    /**
     * `Integrations.Calendar.PushItem`: writes the item's title and due date to the calendar of one binding, which also settles
     * a conflict. Answers the refusal's rule code so the item can say why, in its own words.
     */
    async pushToCalendar(
      workspaceId: string,
      itemId: string,
      integrationId: string,
    ): Promise<{ ok: true } | { ok: false; reason: string }> {
      try {
        await api.post<unknown>(
          endpoints.calendarItems.push(workspaceId, itemId),
          { integrationId },
          { idempotencyKey: key(), ...quiet },
        );
        return { ok: true };
      } catch (error) {
        const code = (error as { ruleCode?: unknown } | null)?.ruleCode;
        return {
          ok: false,
          reason: typeof code === "string" ? code : "failed",
        };
      }
    },
    /** `WorkManagement.BoardItems.ListLinkedPages`: pages the caller may open, plus how many are hidden. */
    async getLinkedPages(itemId: string): Promise<LinkedPagesDto> {
      const dto = await api.get<LinkedPagesResponse | null>(
        endpoints.boardItems.linkedPages(itemId),
        quiet,
      );
      return toLinkedPages(dto);
    },
    /**
     * `Documents.Pages.ListWorkspacePages`: the pages of the workspace the
     * caller may see, for the picker that links one to an item. The server
     * answers a cursor page in id order: read to the end, sorted by title.
     */
    async listWorkspacePages(
      workspaceId: string,
    ): Promise<{ id: string; title: string; parentTitle?: string }[]> {
      type PageOfPages =
        OperationResponse<"Documents.Pages.ListWorkspacePages">;
      const rows: NonNullable<PageOfPages["items"]> = [];
      let cursor: string | null = null;
      do {
        const query = new URLSearchParams({ limit: String(PAGES_PAGE_SIZE) });
        if (cursor) query.set("cursor", cursor);
        const page: PageOfPages | null = await api.get<PageOfPages | null>(
          `${endpoints.pages.list(workspaceId)}?${query}`,
          quiet,
        );
        rows.push(...(page?.items ?? []));
        cursor = page?.nextCursor ?? null;
      } while (cursor);
      return rows
        .flatMap((row) =>
          row.id
            ? [
                {
                  id: row.id,
                  title: row.title?.trim() || "",
                  ...(row.parentTitle ? { parentTitle: row.parentTitle } : {}),
                },
              ]
            : [],
        )
        .sort((a, b) => a.title.localeCompare(b.title));
    },
    /** `WorkManagement.BoardItems.LinkPage`: linking a page twice changes nothing. */
    async linkPage(itemId: string, pageId: string): Promise<void> {
      await api.post<void>(
        endpoints.boardItems.linkPage(itemId),
        { pageId },
        { idempotencyKey: key(), ...quiet },
      );
    },
    /** `WorkManagement.BoardItems.UnlinkPage`: removes this page's link only. */
    async unlinkPage(itemId: string, pageId: string): Promise<void> {
      await api.delete<void>(endpoints.boardItems.unlinkPage(itemId, pageId), {
        idempotencyKey: key(),
        ...quiet,
      });
    },
    /** Ticks (`done`) or unticks a child item. */
    async setChildDone(
      childId: string,
      done: boolean,
      expectedVersion: number,
    ): Promise<void> {
      if (done)
        await api.post<void>(
          `/board-items/${childId}/complete`,
          { expectedVersion },
          { idempotencyKey: key(), ...quiet },
        );
      else
        await api.post<void>(
          `/board-items/${childId}/reopen?expectedVersion=${expectedVersion}`,
          {},
          { idempotencyKey: key(), ...quiet },
        );
    },
  };
}

const failureOf = (error: unknown) =>
  (typeof error === "object" && error !== null ? error : {}) as {
    status?: unknown;
    code?: unknown;
    message?: unknown;
  };

/** Why the server refused a move to another board, from what it answered. */
export function classifyMoveError(
  error: unknown,
): "deps" | "conflict" | "archived" | "error" {
  const { status, code, message } = failureOf(error);
  if (code === "work-management.item.has-dependencies") return "deps";
  if (/archiv/i.test(`${String(code ?? "")} ${String(message ?? "")}`))
    return "archived";
  if (status === 409) return "conflict";
  return "error";
}

/** Why the server refused an archive: a newer edit, no right to, the item gone, or the network. */
export function classifyArchiveError(
  error: unknown,
): "conflict" | "denied" | "gone" | "error" {
  const { status } = failureOf(error);
  if (status === 412 || status === 409) return "conflict";
  if (status === 403) return "denied";
  if (status === 404) return "gone";
  return "error";
}

/** Why the server refused a reminder, and when it can be sent again when it says so. */
export function classifyRemindError(
  error: unknown,
):
  | { kind: "tooSoon"; nextRemindAt: string | null }
  | { kind: "nobody" }
  | { kind: "error" } {
  const { status, code, message } = failureOf(error);
  if (code === REMIND_TOO_SOON_CODE) {
    const when = /at (\S+?)\.?$/.exec(String(message ?? ""))?.[1] ?? null;
    return { kind: "tooSoon", nextRemindAt: when };
  }
  if (status === 400) return { kind: "nobody" };
  return { kind: "error" };
}

/** Why the server refused to bring a deleted item back: past the 30 days, the parent still deleted, gone, no right to, or the network. */
export function classifyRestoreError(
  error: unknown,
): "windowClosed" | "parentDeleted" | "gone" | "denied" | "error" {
  const { status, code } = failureOf(error);
  if (code === RESTORE_WINDOW_CLOSED_CODE) return "windowClosed";
  if (code === RESTORE_PARENT_DELETED_CODE) return "parentDeleted";
  if (status === 404) return "gone";
  if (status === 403) return "denied";
  return "error";
}
