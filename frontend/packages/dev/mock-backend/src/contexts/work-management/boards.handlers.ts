/**
 * Work Management — Boards context handlers.
 *
 * Operations:
 *   boards.listByWorkspace — GET /workspaces/:workspaceId/boards
 *   boards.detail          — GET /boards/:id
 *   boards.full            — GET /boards/:id/full
 *   boards.access          — GET /boards/:boardId/access
 *   boards.planItems       — GET /boards/:boardId/plan-items (gap)
 *   boards.create          — POST /workspaces/:workspaceId/boards
 *   boards.view.get        — GET /boards/:id/view
 *   boards.view.save       — PUT /boards/:id/view
 *   boards.columns.list    — GET /boards/:boardId/fields
 *   boards.columns.create  — POST /boards/:boardId/fields
 *   boards.columns.update  — PATCH /boards/:boardId/fields/:columnId
 *   boards.columns.delete  — DELETE /boards/:boardId/fields/:columnId
 *   boards.columns.move — POST /boards/:boardId/fields/:fieldId/move
 *   boards.options.add     — POST /boards/:boardId/fields/:fieldId/options
 *   boards.options.update  — PATCH /boards/:boardId/fields/:fieldId/options/:optionId
 *   boards.options.remove  — DELETE /boards/:boardId/fields/:fieldId/options/:optionId
 *   boards.options.move    — POST /boards/:boardId/fields/:fieldId/options/:optionId/move
 *   boards.labels.list     — GET /boards/:boardId/labels
 *   boards.labels.create  — POST /boards/:boardId/labels
 *   boards.labels.update   — PATCH /labels/:labelId
 *   boards.labels.delete   — DELETE /labels/:labelId
 *
 * Plan: 06-HANDLERS-PROJECTIONS.md §Work Management split
 */

import { projectComputedValues } from "../../state/mock-computed-values";
import { mockIds } from "../../state/mock-ids";
import type { OperationResponse } from "@notrelix/contracts";
import type {
  BoardDtoApi,
  BoardViewDtoApi,
} from "@notrelix/work-management-core";
import {
  ASSIGNEE_FIELD_ID,
  parseCompoundFilter,
} from "@notrelix/work-management-core";
import { defineMockOperation } from "../../operations/types";
import {
  ok,
  created,
  forbidden,
  noContent,
  notFound,
  validationError,
} from "../../transport/create-response";
import type { MockStore } from "../../state/mock-store";
import {
  projectCardSettings,
  projectVoteValues,
} from "./item-capabilities.handlers";
import { savedViewTypeName } from "../../state/mock-board-saved-views";
import type { MockBoardRecord, MockCardRecord } from "../../state/records";
import {
  preconditionFailed,
  targetSpaceDenied,
} from "../workspace/space-target";
import { unreadCommentCount } from "./item-read-state.handlers";

/** The Board's Space id, masked when the caller cannot see it (GOV-029). */
function visibleSpaceId(
  store: MockStore,
  workspaceId: string,
  spaceId: string | null | undefined,
): string | null {
  if (!spaceId) return null;
  return store.spaces.accessFor(spaceId, store.spaceViewer(workspaceId)) ===
    null
    ? null
    : spaceId;
}

type GeneratedFullBoardDto =
  OperationResponse<"WorkManagement.Boards.GetOverview">;
type GeneratedBoardAccessDto =
  OperationResponse<"WorkManagement.Boards.GetAccess">;

type FullBoardField = NonNullable<GeneratedFullBoardDto["columns"]>[number];
type FullBoardGroup = NonNullable<GeneratedFullBoardDto["lists"]>[number];
type FullBoardItem = NonNullable<FullBoardGroup["boardItems"]>[number];

/** 400 with field errors, as the real API answers a validation failure. */
function optionBadRequest(errors: Record<string, string[]>) {
  return {
    status: 400,
    body: { message: "Validation failed", code: "VALIDATION_ERROR", errors },
  };
}

const OPTION_CATEGORIES = ["todo", "in_progress", "review", "done"] as const;

function optionCategory(
  value: string | null | undefined,
): "todo" | "in_progress" | "review" | "done" | undefined {
  return OPTION_CATEGORIES.find((category) => category === value);
}

/** The backend validator's rules for an option write (name, colour, version, category). */
function optionInputErrors(data: {
  name?: string;
  color?: string;
  category?: string | null;
  expectedVersion?: number;
}): Record<string, string[]> | null {
  const errors: Record<string, string[]> = {};
  if (!data.name?.trim() || data.name.length > 200) {
    errors.name = ["Name is required (200 characters at most)."];
  }
  if (!data.color || data.color.length > 20) {
    errors.color = ["Color is required (20 characters at most)."];
  }
  if (!data.expectedVersion || data.expectedVersion <= 0) {
    errors.expectedVersion = ["ExpectedVersion must be a positive value."];
  }
  if (data.category != null && !optionCategory(data.category)) {
    errors.category = [
      "Category must be one of: todo, in_progress, review, done.",
    ];
  }
  return Object.keys(errors).length > 0 ? errors : null;
}

/** Backend field type names (`FieldType` enum) for the mock column types. */
const FIELD_TYPE_NAMES: Record<string, string> = {
  status: "Status",
  select: "Select",
  multi_select: "MultiSelect",
  long_text: "LongText",
  link: "Link",
  formula: "Formula",
  user: "Person",
  person: "Person",
  date: "Date",
  number: "Number",
  checkbox: "Checkbox",
  vote: "Vote",
  text: "Text",
};

/** Fractional-index style keys that sort in board order ("a00" < "a01"). */
function positionKey(index: number): string {
  return `a${index.toString(36).padStart(2, "0")}`;
}

/** Same rule as the backend read: the first Select named like a priority. */
function isPriorityName(name: string): boolean {
  const normalized = name
    .normalize("NFD")
    .replace(/[\u0300-\u036f]/g, "")
    .replace(/đ/gi, "d")
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, "_")
    .replace(/^_+|_+$/g, "");
  return ["priority", "uu_tien", "do_uu_tien", "muc_uu_tien"].includes(
    normalized,
  );
}

function optionValue(value: unknown): string | null {
  return typeof value === "string" && value.length > 0 ? value : null;
}

/**
 * The item read values (`BoardItemSummaryDto` / `BoardItemDto` additions):
 * key, parent, Status and priority option ids, dates and child progress.
 */
export function projectItemReadValues(card: MockCardRecord, store: MockStore) {
  const columns = store.getColumns(card.boardId);
  const statusColumn = columns.find((c) => c.fieldType === "status");
  const priorityColumn = columns.find(
    (c) => c.fieldType === "select" && isPriorityName(c.name),
  );
  const values = store.getFieldValues(card.id);
  const statusOptionId = statusColumn
    ? optionValue(values[statusColumn.id])
    : null;
  const children = store.getChildCards(card.id);
  const doneIds = new Set(
    (statusColumn?.options ?? [])
      .filter((option) => option.category === "done")
      .map((option) => option.id),
  );
  const childProgress =
    children.length > 0
      ? {
          done: children.filter((child) =>
            doneIds.has(
              optionValue(store.getFieldValues(child.id)[statusColumn!.id]) ??
                "",
            ),
          ).length,
          total: children.length,
        }
      : (card.childProgress ?? { done: 0, total: 0 });
  return {
    itemKey: card.itemKey ?? null,
    parentItemId: card.parentItemId ?? null,
    statusOptionId,
    priorityOptionId: priorityColumn
      ? optionValue(values[priorityColumn.id])
      : null,
    dueAt: card.dueAt ?? null,
    startedAt: card.startedAt ?? null,
    completedAt: card.completedAt ?? null,
    childProgress,
  };
}

export function projectItemMembers(card: MockCardRecord, store: MockStore) {
  return (card.assigneeUserIds ?? []).flatMap((userId) => {
    const user = store.getUser(userId);
    return user
      ? [
          {
            userId,
            name: user.name,
            avatar: user.avatarUrl,
            assignedAt: card.createdAt,
          },
        ]
      : [];
  });
}

/** The open blockers of an item; the mock links are same-board, so each is named like the server does. */
function projectOpenBlockers(card: MockCardRecord, store: MockStore) {
  if (!store.readsBlockers()) return {};
  const open = store
    .getItemLinks(card.id)
    .filter((link) => link.relation === "blocked-by" && !link.card.completedAt);
  const keys = open
    .map((link) => link.card.itemKey)
    .filter((key): key is string => Boolean(key))
    .sort();
  return { openBlockerCount: open.length, openBlockerKey: keys[0] ?? null };
}

function projectItemSummary(
  card: MockCardRecord,
  index: number,
  store: MockStore,
): FullBoardItem {
  const members = projectItemMembers(card, store);
  const checklistItems = store
    .getCardChecklists(card.id)
    .flatMap((checklist) => checklist.items);
  return {
    id: card.id,
    name: card.title,
    memberCount: members.length,
    members,
    labels: store.getCardLabels(card.id).map((label) => ({
      labelId: label.id,
      name: label.name,
      color: label.color,
    })),
    checklistProgress: checklistItems.filter((item) => item.isChecked).length,
    checklistTotal: checklistItems.length,
    commentCount: store.getCardComments(card.id).length,
    unreadCommentCount: unreadCommentCount(store, card.id),
    attachmentCount: 0,
    position: positionKey(index),
    createdAt: card.createdAt,
    updatedAt: card.updatedAt,
    version: card.version ?? 1,
    ...projectItemReadValues(card, store),
    ...projectOpenBlockers(card, store),
    // The stored custom values and the Formula results, evaluated on each read.
    ...projectCardSettings(store, card.id),
    fieldValues: {
      ...store.getFieldValues(card.id),
      ...projectVoteValues(store, card.id, card.boardId),
    },
    computedValues: projectComputedValues(
      store.getColumns(card.boardId),
      store.getFieldValues(card.id),
    ),
  };
}

function projectField(
  column: ReturnType<MockStore["getColumns"]>[number],
  index: number,
  itemIds: readonly string[],
  store: MockStore,
): FullBoardField {
  // Live Items holding each option, as the backend counts them.
  const holders = (optionId: string) =>
    itemIds.filter((id) => {
      const value = store.getFieldValues(id)[column.id];
      return Array.isArray(value)
        ? value.includes(optionId)
        : value === optionId;
    }).length;
  const fieldType =
    FIELD_TYPE_NAMES[column.fieldType.trim().toLowerCase()] ?? "Text";
  return {
    id: column.id,
    boardId: column.boardId,
    name: column.name,
    fieldType,
    settings: column.settings ?? "{}",
    defaultValue: column.defaultValue ?? null,
    position: positionKey(index + 1),
    isSystem: fieldType === "Status",
    isDeleted: false,
    version: column.version ?? 1,
    ...(fieldType === "Status" ||
    fieldType === "Select" ||
    fieldType === "MultiSelect"
      ? {
          options: (column.options ?? []).map((option) => ({
            id: option.id,
            name: option.name,
            color: option.color,
            position: option.position,
            category: option.category ?? null,
            itemCount: holders(option.id),
          })),
        }
      : {}),
  };
}

interface PagedLane {
  readonly optionId: string;
  readonly total: number;
  /** The items that pass the filter, in stored (due) order. */
  readonly matches: readonly MockCardRecord[];
}

/**
 * The Status lanes of a board the server reads a page at a time, under the filter wire form. Only the conditions the
 * large board draws are read (a status or a person); any other condition lets an item through.
 */
function pagedLanes(
  board: MockBoardRecord,
  store: MockStore,
  filterWire: string,
): PagedLane[] {
  const status = store
    .getColumns(board.id)
    .find((column) => column.fieldType === "status");
  if (!status) return [];
  const filter = parseCompoundFilter(filterWire);
  const personColumns = new Set(
    store
      .getColumns(board.id)
      .filter(
        (column) =>
          column.fieldType === "user" || column.fieldType === "person",
      )
      .map((column) => column.id),
  );
  const passes = (card: MockCardRecord) => {
    if (!filter || filter.conditions.length === 0) return true;
    const results = filter.conditions.map((condition) => {
      if (condition.operator !== "has_any") return true;
      if (condition.fieldId === status.id)
        return condition.values.includes(
          String(store.getFieldValues(card.id)[status.id] ?? ""),
        );
      if (
        condition.fieldId === ASSIGNEE_FIELD_ID ||
        personColumns.has(condition.fieldId)
      )
        return (card.assigneeUserIds ?? []).some((id) =>
          condition.values.includes(id),
        );
      return true;
    });
    return filter.join === "or"
      ? results.some(Boolean)
      : results.every(Boolean);
  };
  const cards = store
    .getLists(board.id)
    .flatMap((list) => store.getCards(list.id))
    .filter((card) => !card.isArchived && !card.parentItemId);
  return (status.options ?? []).map((option) => {
    const inLane = cards.filter(
      (card) => store.getFieldValues(card.id)[status.id] === option.id,
    );
    return {
      optionId: option.id,
      total: inLane.length,
      matches: inLane.filter(passes),
    };
  });
}

/** `GET /boards/{id}/full` in the shape of the generated `FullBoardDto`. */
function projectFullBoard(
  board: MockBoardRecord,
  store: MockStore,
  paged?: { readonly size: number; readonly filter: string },
): GeneratedFullBoardDto {
  const lanes = paged ? pagedLanes(board, store, paged.filter) : undefined;
  const firstPage = lanes
    ? new Set(
        lanes.flatMap((lane) =>
          lane.matches.slice(0, paged!.size).map((card) => card.id),
        ),
      )
    : undefined;
  const itemIds = store
    .getLists(board.id)
    .flatMap((list) => store.getCards(list.id))
    .filter((card) => !card.isArchived)
    .map((card) => card.id);
  const titleField: FullBoardField = {
    // Like the backend: a synthetic, read-only title column with the Board id.
    id: board.id,
    boardId: board.id,
    name: "Task",
    fieldType: "text",
    settings: '{"system":"title"}',
    defaultValue: null,
    position: positionKey(0),
    isSystem: true,
    isDeleted: false,
    version: 0,
  };
  return {
    id: board.id,
    workspaceId: board.workspaceId,
    title: board.title,
    description: board.description ?? null,
    background: JSON.stringify(board.background),
    visibility: board.visibility === "private" ? "Private" : "Workspace",
    columns: [
      titleField,
      ...store
        .getColumns(board.id)
        .map((column, index) => projectField(column, index, itemIds, store)),
    ],
    lists: store.getLists(board.id).map((list, index) => ({
      id: list.id,
      title: list.title,
      color: list.color ?? null,
      position: positionKey(index),
      isArchived: false,
      version: 1,
      boardItems: store
        .getCards(list.id)
        .filter(
          (card) =>
            !card.parentItemId &&
            !card.isArchived &&
            (!firstPage || firstPage.has(card.id)),
        )
        .map((card, cardIndex) => projectItemSummary(card, cardIndex, store)),
    })),
    ...(lanes
      ? {
          lanes: lanes.map((lane) => ({
            optionId: lane.optionId,
            itemCount: lane.total,
            filteredCount: lane.matches.length,
            nextCursor:
              lane.matches.length > paged!.size ? String(paged!.size) : null,
          })),
          totalItems: lanes.reduce((sum, lane) => sum + lane.total, 0),
          filteredTotal: lanes.reduce(
            (sum, lane) => sum + lane.matches.length,
            0,
          ),
        }
      : {}),
    members: projectBoardPeople(board.id, store, false),
    viewers: projectBoardPeople(board.id, store, true),
    version: board.version ?? 1,
    spaceId: visibleSpaceId(store, board.workspaceId, board.spaceId),
    itemKeyPrefix: board.itemKeyPrefix ?? null,
    isArchived: board.isArchived,
  };
}

/**
 * Gap fields `departmentName` / `departmentColor` (CTR-GAP-WS-BOARD-DEPARTMENT):
 * the department the Board sits in, named even when the caller cannot see the
 * Space (a Board shared with them), as the Board header and the sidebar's
 * "Được chia sẻ với bạn" draw it.
 */
function departmentOfBoard(store: MockStore, board: MockBoardRecord) {
  let current = board.spaceId
    ? store.spaces.getSpace(board.spaceId)
    : undefined;
  const seen = new Set<string>();
  while (current?.parentId && !seen.has(current.id)) {
    seen.add(current.id);
    current = store.spaces.getSpace(current.parentId);
  }
  return current
    ? { departmentName: current.name, departmentColor: current.color ?? null }
    : { departmentName: null, departmentColor: null };
}

type AccessLevel = "viewer" | "commenter" | "editor" | "manager";
const LEVEL_RANK: Record<AccessLevel, number> = {
  viewer: 0,
  commenter: 1,
  editor: 2,
  manager: 3,
};
const SPACE_LEVEL: Record<string, AccessLevel> = {
  Manager: "manager",
  Editor: "editor",
  Viewer: "viewer",
};

/**
 * The caller's board access, after the backend's order: workspace Owner;
 * then the highest of the explicit entry and the Space or workspace default
 * (ties go to the explicit entry). Guests reach a board only through an
 * entry, except the mock's unplaced boards (which every member can open).
 * `null` = no access, answered NotFound like a missing board.
 */
/**
 * Whether the caller may change the items of a board, after the board
 * access read: editors and managers may, commenters and viewers may not
 * (the server's UpdateItem and MoveItem actions).
 */
export function canWriteBoardItems(boardId: string, store: MockStore): boolean {
  const board = store.getBoard(boardId);
  if (!board) return false;
  const access = projectBoardAccess(board, store);
  return access?.myLevel === "editor" || access?.myLevel === "manager";
}

/** Whether the caller can read a board (any level of access). */
export function canReadBoard(boardId: string, store: MockStore): boolean {
  const board = store.getBoard(boardId);
  return board ? projectBoardAccess(board, store) !== null : false;
}

/** Whether the caller edits a board (an Editor or a Manager). */
export function canEditBoard(boardId: string, store: MockStore): boolean {
  const board = store.getBoard(boardId);
  if (!board) return false;
  const level = projectBoardAccess(board, store)?.myLevel as
    AccessLevel | undefined;
  return level !== undefined && LEVEL_RANK[level] >= LEVEL_RANK.editor;
}

/** Whether the caller may comment and react on a board's items (a Commenter or more). */
export function canCommentOnBoard(boardId: string, store: MockStore): boolean {
  const board = store.getBoard(boardId);
  if (!board) return false;
  const level = projectBoardAccess(board, store)?.myLevel as
    AccessLevel | undefined;
  return level !== undefined && LEVEL_RANK[level] >= LEVEL_RANK.commenter;
}

/** Whether the caller manages a board: only a manager opens its settings. */
export function canManageBoard(boardId: string, store: MockStore): boolean {
  const board = store.getBoard(boardId);
  if (!board) return false;
  return projectBoardAccess(board, store)?.myLevel === "manager";
}

function projectBoardAccess(
  board: MockBoardRecord,
  store: MockStore,
): GeneratedBoardAccessDto | null {
  const role = store.getCurrentMemberRole(board.workspaceId);
  if (role === null) return null;
  const me = store.getCurrentUser().id;
  const grant = store.getBoardGrant(board.id, me);
  const grantor = grant ? store.getUser(grant.grantedByUserId) : undefined;
  const fromGrant = grant
    ? {
        level: grant.level as AccessLevel,
        kind: role === "guest" ? "guest" : "explicit",
        grantedBy: grantor ? { userId: grantor.id, name: grantor.name } : null,
      }
    : null;

  let fromRole: { level: AccessLevel; kind: string } | null = null;
  if (role === "owner") {
    fromRole = { level: "manager", kind: "owner" };
  } else if (board.spaceId) {
    if (role === "admin")
      fromRole = { level: "manager", kind: "workspace-admin" };
    else if (role === "member") {
      const access = store.spaces.accessFor(
        board.spaceId,
        store.spaceViewer(board.workspaceId),
      );
      if (access)
        fromRole = { level: SPACE_LEVEL[access] ?? "viewer", kind: "space" };
    }
  } else {
    fromRole =
      role === "guest"
        ? { level: "viewer", kind: "guest" }
        : { level: "editor", kind: "workspace" };
  }

  const chosen =
    role === "owner"
      ? fromRole
      : fromGrant &&
          (!fromRole ||
            LEVEL_RANK[fromGrant.level] >= LEVEL_RANK[fromRole.level])
        ? fromGrant
        : fromRole;
  if (!chosen) return null;

  const isManager = chosen.level === "manager";
  const audience = store.getBoardAudience(board.id);
  const sources = audience
    ? audience.sources.map((source) => {
        if (source.kind === "space" && source.id) {
          const visible = visibleSpaceId(store, board.workspaceId, source.id);
          return {
            kind: source.kind,
            id: visible,
            name: visible
              ? (store.spaces.getSpace(visible)?.name ?? null)
              : null,
            count: source.count,
          };
        }
        const named = isManager && source.kind !== "guest";
        return {
          kind: source.kind,
          id: named ? source.id : null,
          name: named ? source.name : null,
          count: source.count,
        };
      })
    : [
        {
          kind: "user",
          id: null,
          name: null,
          count: store
            .getWorkspaceMembers(board.workspaceId)
            .filter((member) => member.role !== "guest").length,
        },
      ];
  return {
    boardId: board.id,
    version: board.version ?? 1,
    myLevel: chosen.level,
    mySource: {
      kind: chosen.kind,
      ...("grantedBy" in chosen && chosen.grantedBy
        ? { grantedBy: chosen.grantedBy }
        : {}),
    },
    peopleCount: sources.reduce((sum, source) => sum + source.count, 0),
    guestCount: audience?.guestCount ?? 0,
    peopleCountComplete: false,
    sources,
  };
}

/**
 * The mock world is rebuilt on every page load. A view's saved config (column
 * widths, Kanban settings) is kept in the browser's session storage so a
 * reload shows what was saved, like the real backend's stored view would.
 * Outside a browser (node tests) there is no storage and nothing is kept.
 */
const VIEW_CONFIG_KEY = (boardId: string) =>
  `notrelix-mock-board-view-config:${boardId}`;

export function readKeptViewConfig(boardId: string): string | null {
  try {
    return globalThis.sessionStorage?.getItem(VIEW_CONFIG_KEY(boardId)) ?? null;
  } catch {
    return null;
  }
}

export function keepViewConfig(boardId: string, config: string): void {
  try {
    globalThis.sessionStorage?.setItem(VIEW_CONFIG_KEY(boardId), config);
  } catch {
    // Storage blocked: the view lasts until the page reloads.
  }
}

type RetiredBoardApi =
  OperationResponse<"WorkManagement.Boards.ListDeleted">[number];

const RESTORE_WINDOW_MS = 30 * 24 * 60 * 60 * 1000;

interface MockDeletedBoardSeed {
  readonly id: string;
  readonly title: string;
  readonly spaceId?: string | null;
  readonly daysAgo: number;
  /** Deleted by someone else: listed only to whoever manages it. */
  readonly byOther?: boolean;
}

function seedDeletedBoardsFromHook(store: MockStore, workspaceId: string) {
  const seeds = (globalThis as { __mockDeletedBoards?: MockDeletedBoardSeed[] })
    .__mockDeletedBoards;
  if (!Array.isArray(seeds)) return;
  for (const seed of seeds) {
    if (store.getDeletedBoard(seed.id) || store.getBoard(seed.id)) continue;
    const at = store.getClock().offsetDays(-seed.daysAgo);
    store.seedDeletedBoard(
      {
        id: seed.id,
        workspaceId,
        title: seed.title,
        background: { type: "color", value: "#0079BF" },
        visibility: "workspace",
        isArchived: false,
        createdAt: at,
        updatedAt: at,
        version: 2,
        spaceId: seed.spaceId ?? null,
      } as MockBoardRecord,
      at,
      seed.byOther ? "mock-user-someone-else" : store.getCurrentUser().id,
    );
  }
}

export const boardsOperations = [
  // ─── GET /workspaces/:workspaceId/boards ──────────────────────────────────

  defineMockOperation<{ workspaceId: string }, never, BoardDtoApi[]>({
    id: "boards.listByWorkspace",
    contract: { kind: "gap", gapId: "CTR-GAP-TODO" } as any,
    method: "GET",
    route: "/workspaces/:workspaceId/boards",
    async handle({ params, store }) {
      // Only the Boards the caller can open (a private department's Boards,
      // reached through the Space, are not listed to people outside it).
      const boards = store
        .getBoards(params.workspaceId)
        .filter((board) => projectBoardAccess(board, store) !== null);
      return ok<BoardDtoApi[]>(
        boards.map((b) => ({
          id: b.id,
          workspaceId: b.workspaceId,
          title: b.title,
          description: b.description ?? null,
          background: JSON.stringify(b.background),
          visibility: b.visibility,
          isArchived: b.isArchived,
          memberCount: 1,
          listCount: store.getLists(b.id).length,
          createdAt: b.createdAt,
          version: b.version ?? 1,
          spaceId: visibleSpaceId(store, params.workspaceId, b.spaceId),
          itemKeyPrefix: b.itemKeyPrefix ?? null,
          ...departmentOfBoard(store, b),
          // Gap field `canAddItems` (CTR-GAP-WM-TABLE-BULK): whether the
          // caller may add items, for the table's "Chuyển board" targets.
          canAddItems: canWriteBoardItems(b.id, store),
        })),
      );
    },
  }),

  // ─── GET /boards/:id ─────────────────────────────────────────────────────

  defineMockOperation<{ id: string }, never, BoardDtoApi>({
    id: "boards.detail",
    contract: { kind: "gap", gapId: "CTR-GAP-TODO" } as any,
    method: "GET",
    route: "/boards/:id",
    async handle({ params, store }) {
      const b = store.getBoard(params.id);
      if (!b) return notFound("Board not found");
      return ok<BoardDtoApi>({
        id: b.id,
        workspaceId: b.workspaceId,
        title: b.title,
        description: b.description ?? null,
        background: JSON.stringify(b.background),
        visibility: b.visibility,
        isArchived: b.isArchived,
        memberCount: 1,
        listCount: store.getLists(b.id).length,
        createdAt: b.createdAt,
        version: b.version ?? 1,
        itemKeyPrefix: b.itemKeyPrefix ?? null,
      } as BoardDtoApi);
    },
  }),

  // ─── PATCH /boards/:id (board settings: name, description, colour, key) ───

  defineMockOperation<
    { id: string },
    {
      expectedVersion?: number;
      title?: string | null;
      description?: string | null;
      background?: string | null;
      itemKeyPrefix?: string | null;
    },
    void
  >({
    id: "boards.rename",
    contract: { kind: "openapi", operationId: "WorkManagement.Boards.Rename" },
    method: "PATCH",
    route: "/boards/:id",
    async handle({ params, body, store }) {
      const board = store.getBoard(params.id);
      if (!board) return notFound("Board not found");
      if (!canManageBoard(board.id, store)) return forbidden();
      if (
        body?.expectedVersion !== undefined &&
        body.expectedVersion !== (board.version ?? 1)
      )
        return preconditionFailed();
      const title = body?.title?.trim();
      if (title === "") return validationError({ title: ["Required."] });
      store.patchBoard(board.id, {
        ...(title ? { title } : {}),
        ...(body?.description != null ? { description: body.description } : {}),
        ...(body?.background
          ? { background: { type: "color" as const, value: body.background } }
          : {}),
        ...(body?.itemKeyPrefix
          ? { itemKeyPrefix: body.itemKeyPrefix.toUpperCase() }
          : {}),
      });
      return ok<void>(undefined);
    },
  }),

  // ─── POST /boards/:id/archive ─────────────────────────────────────────────

  defineMockOperation<{ id: string }, never, void>({
    id: "boards.archive",
    contract: { kind: "openapi", operationId: "WorkManagement.Boards.Archive" },
    method: "POST",
    route: "/boards/:id/archive",
    async handle({ params, store }) {
      const board = store.getBoard(params.id);
      if (!board) return notFound("Board not found");
      if (!canManageBoard(board.id, store)) return forbidden();
      store.patchBoard(board.id, { isArchived: true });
      return ok<void>(undefined);
    },
  }),

  // ─── DELETE /boards/:id ───────────────────────────────────────────────────

  defineMockOperation<{ id: string }, never, void>({
    id: "boards.delete",
    contract: { kind: "openapi", operationId: "WorkManagement.Boards.Delete" },
    method: "DELETE",
    route: "/boards/:id",
    async handle({ params, store }) {
      const board = store.getBoard(params.id);
      if (!board) return notFound("Board not found");
      if (!canManageBoard(board.id, store)) return forbidden();
      store.deleteBoard(board.id);
      return ok<void>(undefined);
    },
  }),

  // ─── GET /workspaces/:workspaceId/boards/archived ─────────────────────────
  // The archived boards the caller can read (the archived tab of the same page).

  defineMockOperation<{ workspaceId: string }, never, RetiredBoardApi[]>({
    id: "boards.listArchived",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.Boards.ListArchived",
    },
    method: "GET",
    route: "/workspaces/:workspaceId/boards/archived",
    async handle({ params, store }) {
      const rows = store
        .getBoards(params.workspaceId)
        .filter(
          (board) =>
            board.isArchived && projectBoardAccess(board, store) !== null,
        )
        .map((board) => ({
          id: board.id,
          workspaceId: board.workspaceId,
          title: board.title,
          background: board.background.value,
          visibility: board.visibility,
          version: board.version ?? 1,
          spaceId: visibleSpaceId(store, params.workspaceId, board.spaceId),
          itemKeyPrefix: board.itemKeyPrefix ?? null,
          retiredAt: board.updatedAt ?? board.createdAt,
          restorableUntil: null,
        }));
      return ok(rows as RetiredBoardApi[]);
    },
  }),

  // ─── GET /workspaces/:workspaceId/boards/deleted (UC-WM-A07) ──────────────
  // The boards deleted in the last 30 days that the caller can restore: the deleter, and whoever
  // manages the board (a workspace Owner, a Space manager, a board Owner or Admin). `?spaceId=`
  // narrows to one Space. Test hook: `globalThis.__mockDeletedBoards` seeds deleted boards
  // ({ id, title, spaceId?, daysAgo, byOther? }) once per page load.

  defineMockOperation<{ workspaceId: string }, never, RetiredBoardApi[]>({
    id: "boards.listDeleted",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.Boards.ListDeleted",
    },
    method: "GET",
    route: "/workspaces/:workspaceId/boards/deleted",
    async handle({ params, query, store }) {
      seedDeletedBoardsFromHook(store, params.workspaceId);
      const me = store.getCurrentUser().id;
      const now = Date.parse(store.getClock().isoNow());
      const spaceFilter = query.spaceId ?? null;
      const rows = store
        .getDeletedBoards(params.workspaceId)
        .filter(
          (entry) =>
            now - Date.parse(entry.deletedAt) <= RESTORE_WINDOW_MS &&
            (!spaceFilter || entry.board.spaceId === spaceFilter) &&
            (entry.deletedBy === me ||
              projectBoardAccess(entry.board, store)?.myLevel === "manager"),
        )
        .map((entry) => ({
          id: entry.board.id,
          workspaceId: entry.board.workspaceId,
          title: entry.board.title,
          background: entry.board.background.value,
          visibility: entry.board.visibility,
          version: entry.board.version ?? 1,
          spaceId: visibleSpaceId(
            store,
            params.workspaceId,
            entry.board.spaceId,
          ),
          itemKeyPrefix: entry.board.itemKeyPrefix ?? null,
          retiredAt: entry.deletedAt,
          restorableUntil: store
            .getClock()
            .offsetSeconds(
              (Date.parse(entry.deletedAt) + RESTORE_WINDOW_MS - now) / 1000,
            ),
        }));
      return ok(rows as RetiredBoardApi[]);
    },
  }),

  // ─── POST /boards/:id/restore (UC-WM-A07) ──────────────────────────────────
  // Test hook: `globalThis.__mockBoardRestoreWindowElapsed` refuses with the window rule code.

  defineMockOperation<{ id: string }, { expectedVersion?: number }, void>({
    id: "boards.restore",
    contract: { kind: "openapi", operationId: "WorkManagement.Boards.Restore" },
    method: "POST",
    route: "/boards/:id/restore",
    async handle({ params, body, store }) {
      // Restoring an active board is a no-op.
      if (store.getBoard(params.id)) return noContent();
      const entry = store.getDeletedBoard(params.id);
      if (!entry) return notFound("Board not found");
      const me = store.getCurrentUser().id;
      if (
        entry.deletedBy !== me &&
        projectBoardAccess(entry.board, store)?.myLevel !== "manager"
      )
        return notFound("Board not found");
      if (
        body?.expectedVersion !== undefined &&
        body.expectedVersion !== (entry.board.version ?? 1)
      )
        return preconditionFailed();
      const now = Date.parse(store.getClock().isoNow());
      if (
        (globalThis as { __mockBoardRestoreWindowElapsed?: boolean })
          .__mockBoardRestoreWindowElapsed === true ||
        now - Date.parse(entry.deletedAt) > RESTORE_WINDOW_MS
      )
        return {
          status: 422,
          body: {
            message: "The 30-day window to restore this board has passed.",
            errorCode: "WorkManagement_Board_RestoreWindowElapsed",
            ruleCode: "WorkManagement_Board_RestoreWindowElapsed",
          },
        } as never;
      store.restoreDeletedBoard(entry.board.id);
      return noContent();
    },
  }),

  // ─── GET /boards/:id/full ─────────────────────────────────────────────────

  defineMockOperation<{ id: string }, never, GeneratedFullBoardDto>({
    id: "boards.full",
    contract: { kind: "gap", gapId: "CTR-GAP-TODO" } as any,
    method: "GET",
    route: "/boards/:id/full",
    async handle({ params, store, request }) {
      const b = store.getBoard(params.id);
      if (!b) return notFound("Board not found");
      const query = new URL(request.url).searchParams;
      const size = Number(query.get("pageSize"));
      return ok<GeneratedFullBoardDto>(
        projectFullBoard(
          b,
          store,
          store.isPagedBoard(b.id) && size > 0
            ? { size, filter: query.get("filter") ?? "" }
            : undefined,
        ),
      );
    },
  }),

  // ─── GET /boards/:boardId/items/lanes/:lane ───────────────────────────────

  defineMockOperation<{ boardId: string; lane: string }, never, unknown>({
    id: "boards.lane",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.BoardItems.ListLane",
    },
    method: "GET",
    route: "/boards/:boardId/items/lanes/:lane",
    async handle({ params, store, request }) {
      const board = store.getBoard(params.boardId);
      if (!board || !store.isPagedBoard(board.id))
        return notFound("Board not found");
      const query = new URL(request.url).searchParams;
      const lanes = pagedLanes(board, store, query.get("filter") ?? "");
      const lane = lanes.find((entry) => entry.optionId === params.lane);
      if (!lane) return notFound("Lane not found");
      const start = Math.max(0, Number(query.get("cursor") ?? 0) || 0);
      const limit = Math.min(
        200,
        Math.max(1, Number(query.get("limit")) || 50),
      );
      const page = lane.matches.slice(start, start + limit);
      const next = start + page.length;
      return ok({
        items: page.map((card, index) => ({
          groupId: card.listId,
          item: projectItemSummary(card, start + index, store),
        })),
        itemCount: lane.total,
        filteredCount: lane.matches.length,
        nextCursor: next < lane.matches.length ? String(next) : null,
      });
    },
  }),

  // ─── GET /boards/:boardId/access ─────────────────────────────────────────

  defineMockOperation<{ boardId: string }, never, GeneratedBoardAccessDto>({
    id: "boards.access",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.Boards.GetAccess",
    },
    method: "GET",
    route: "/boards/:boardId/access",
    async handle({ params, store }) {
      const board = store.getBoard(params.boardId);
      // No access answers exactly like a missing board.
      const access = board ? projectBoardAccess(board, store) : null;
      if (!board || !access) return notFound("Board not found");
      return ok<GeneratedBoardAccessDto>(access);
    },
  }),

  // Gap CTR-GAP-WM-PLAN-ITEMS: the phases and milestones the Calendar and the
  // Timeline draw beside the items.

  defineMockOperation<{ boardId: string }, never, unknown>({
    id: "boards.planItems",
    contract: { kind: "gap", gapId: "CTR-GAP-WM-PLAN-ITEMS" },
    method: "GET",
    route: "/boards/:boardId/plan-items",
    async handle({ params, store }) {
      const board = store.getBoard(params.boardId);
      const access = board ? projectBoardAccess(board, store) : null;
      if (!board || !access) return notFound("Board not found");
      return ok(store.getPlan(board.id));
    },
  }),

  // ─── POST /workspaces/:workspaceId/boards ─────────────────────────────────

  defineMockOperation<
    { workspaceId: string },
    { title?: string; description?: string },
    string
  >({
    id: "boards.create",
    contract: { kind: "openapi", operationId: "WorkManagement.Boards.Create" },
    method: "POST",
    route: "/workspaces/:workspaceId/boards",
    async handle({ params, body, store }) {
      const data = (body ?? {}) as {
        title?: string;
        description?: string;
        spaceId?: string | null;
      };
      const denied = targetSpaceDenied(
        store,
        params.workspaceId,
        data.spaceId ?? null,
      );
      if (denied) return denied;
      const newBoard = store.createBoard(params.workspaceId, {
        title: data.title,
        description: data.description,
        spaceId: data.spaceId ?? null,
      });
      // Like the producer (`ToCreatedResult`): 201 with the new Board id.
      return created<string>(newBoard.id);
    },
  }),

  // ─── POST /boards/:boardId/move-to-space (GOV-028) ─────────────────────────

  defineMockOperation<
    { boardId: string },
    { spaceId?: string | null; expectedVersion?: number },
    void
  >({
    id: "boards.moveToSpace",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.Boards.MoveToSpace",
    },
    method: "POST",
    route: "/boards/:boardId/move-to-space",
    async handle({ params, body, store, request }) {
      if (!request.headers.get("Idempotency-Key")) {
        return validationError({
          "Idempotency-Key": ["The header is required."],
        });
      }
      const board = store.getBoard(params.boardId);
      if (!board || !store.isCurrentMemberOf(board.workspaceId))
        return notFound();
      const role = store.getCurrentMemberRole(board.workspaceId);
      // ManageBoard on the source (guests never manage Boards here).
      if (role === "guest") return forbidden();
      const target = body?.spaceId ?? null;
      const denied = targetSpaceDenied(store, board.workspaceId, target);
      if (denied) return denied;
      // WM-MoveBoard frame 6 (a spec's init script sets `__mockMoveRace`): someone else moved the Board to
      // Marketing just before, so this write is stale and the answer names them, like the producer's 412.
      const race = globalThis as {
        __mockMoveRace?: boolean;
        __mockMoveDenied?: boolean;
        __mockMoveHold?: boolean;
      };
      // WM-MoveBoard frame 9: the person may not move it (ManageBoard or CreateBoard on the target refused).
      if (race.__mockMoveDenied) return forbidden();
      // WM-MoveBoard frame 7: the request stays on its way until the spec clears the flag.
      while (race.__mockMoveHold)
        await new Promise((resolve) => setTimeout(resolve, 50));
      if (race.__mockMoveRace) {
        race.__mockMoveRace = false;
        const current = board.version ?? 1;
        store.placeBoard(board.id, mockIds.spaces.marketing, current);
        const stale = preconditionFailed();
        return {
          ...stale,
          body: { ...stale.body, changedByName: "Hà Nguyễn" },
        };
      }
      switch (store.placeBoard(board.id, target, body?.expectedVersion)) {
        case "ok":
          return noContent();
        case "not-found":
          return notFound();
        case "stale":
          return preconditionFailed();
      }
    },
  }),

  // ─── GET /boards/:boardId/move-impact ──────────────────────────────────────

  // The mock world has one access model per Board, so a move gains or strands no one, except the ERP Board
  // leaving Công nghệ for Kế toán or Marketing, which carries the numbers of the WM-MoveBoard mockup: 22 people
  // lose it, three of them with unfinished items (Kế toán only), 18 or 12 gain it. Elsewhere the answer says the
  // move is allowed and names the target Space (`unchanged` when the Board is already there).
  defineMockOperation<{ boardId: string }, never, Record<string, unknown>>({
    id: "boards.moveImpact",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.Boards.GetMoveImpact",
    },
    method: "GET",
    route: "/boards/:boardId/move-impact",
    async handle({ params, store, request }) {
      const board = store.getBoard(params.boardId);
      if (!board || !store.isCurrentMemberOf(board.workspaceId))
        return notFound();
      const target =
        new URL(request.url).searchParams.get("targetSpaceId") ?? null;
      const denied = targetSpaceDenied(store, board.workspaceId, target);
      if (denied) return denied;
      const fromEngineering = board.spaceId === mockIds.spaces.engineering;
      const toAccounting = target === mockIds.spaces.accounting;
      const toMarketing = target === mockIds.spaces.marketing;
      // WM-MoveBoard frame 5 (a spec's init script sets `__mockMovePrivate`, or the Board is Private): a Private
      // Board keeps everyone's access, like the producer's placement reach.
      const isPrivate =
        (globalThis as { __mockMovePrivate?: boolean }).__mockMovePrivate ===
          true || board.visibility === "private";
      const carries =
        !isPrivate && fromEngineering && (toAccounting || toMarketing);
      return ok({
        boardId: board.id,
        targetSpaceId: target,
        targetSpaceName: target ? store.spaces.getSpace(target)?.name : null,
        unchanged: (board.spaceId ?? null) === target,
        losingCount: carries ? 22 : 0,
        gainingCount: isPrivate ? 0 : toAccounting ? 18 : toMarketing ? 12 : 0,
        everyoneGains: false,
        everyoneLoses: false,
        targetPeople: isPrivate ? 0 : toAccounting ? 18 : toMarketing ? 12 : 0,
        stranded:
          carries && toAccounting
            ? [
                {
                  userId: mockIds.users.owner,
                  name: "Trần Minh Quân",
                  items: 2,
                  overdue: 1,
                },
                {
                  userId: mockIds.users.member,
                  name: "Phan Ngọc Anh",
                  items: 1,
                  overdue: 0,
                },
                {
                  userId: mockIds.users.viewer,
                  name: "Vũ Thanh",
                  items: 1,
                  overdue: 0,
                },
              ]
            : [],
        strandedCount: carries && toAccounting ? 3 : 0,
        strandedItems: carries && toAccounting ? 4 : 0,
        strandedOverdue: carries && toAccounting ? 1 : 0,
        keptNames: carries
          ? [
              "Lê Hoàng Phúc",
              "Nguyễn Thu Hà",
              "Nhóm Kế toán tổng hợp",
              "Đỗ Khánh Linh",
              "khách Đặng Minh Tuấn",
            ]
          : [],
        keptCount: carries ? 5 : 0,
        keptTeamCount: 0,
        boardVersion: board.version ?? 0,
        isPrivate,
      });
    },
  }),

  // ─── GET /boards/:id/view ─────────────────────────────────────────────────

  defineMockOperation<{ id: string }, never, BoardViewDtoApi>({
    id: "boards.view.get",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.BoardViews.Get",
    } as any,
    method: "GET",
    route: "/boards/:id/views",
    async handle({ params, store }) {
      const b = store.getBoard(params.id);
      if (!b) return notFound("Board not found");
      const v = store.savedViews.defaultShared(params.id);
      return ok<BoardViewDtoApi>({
        type: v?.type ?? "Table",
        config: readKeptViewConfig(params.id) ?? v?.config ?? "{}",
      });
    },
  }),

  // ─── PUT /boards/:id/view ─────────────────────────────────────────────────

  defineMockOperation<
    { id: string },
    { viewMode?: string; config?: string; filters?: string },
    void
  >({
    id: "boards.view.save",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.BoardViews.Save",
    } as any,
    method: "PUT",
    route: "/boards/:id/views",
    async handle({ params, body, store }) {
      const b = store.getBoard(params.id);
      if (!b) return notFound("Board not found");
      const data = (body ?? {}) as {
        viewMode?: string;
        config?: string;
        filters?: string;
      };
      // Like the producer: the board's shared default view takes the config,
      // or is made when the board has none; a view's type never changes.
      const existing = store.savedViews.defaultShared(params.id);
      if (existing) {
        existing.config = data.config ?? "{}";
        existing.version += 1;
      } else {
        store.savedViews.add({
          boardId: params.id,
          name: savedViewTypeName(data.viewMode) ?? "Table",
          type: savedViewTypeName(data.viewMode) ?? "Table",
          config: data.config ?? "{}",
          visibility: "Board",
          createdBy: store.getCurrentUser().id,
        });
      }
      keepViewConfig(params.id, data.config ?? "{}");
      return ok<void>(undefined);
    },
  }),

  // ─── GET /boards/:boardId/fields ─────────────────────────────────────────

  defineMockOperation<{ boardId: string }, never, unknown[]>({
    id: "boards.columns.list",
    contract: { kind: "gap", gapId: "CTR-GAP-TODO" } as any,
    method: "GET",
    route: "/boards/:boardId/fields",
    async handle({ params, store }) {
      const cols = store.getColumns(params.boardId);
      return ok(
        cols.map((c) => ({
          id: c.id,
          boardId: c.boardId,
          name: c.name,
          fieldType: c.fieldType,
          settings: c.settings ? JSON.parse(c.settings) : undefined,
          position: c.position,
          isHidden: c.isHidden ?? false,
        })),
      );
    },
  }),

  // ─── POST /boards/:boardId/fields ────────────────────────────────────────

  defineMockOperation<
    { boardId: string },
    { name: string; fieldType: string; settings?: string; position?: number },
    string
  >({
    id: "boards.columns.create",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.BoardFields.Create",
    } as any,
    method: "POST",
    route: "/boards/:boardId/fields",
    async handle({ params, body, store }) {
      // The producer's request names the type `type`, with `settingsJson`.
      const data = body as {
        name: string;
        fieldType?: string;
        type?: string;
        settings?: string;
        settingsJson?: string;
        position?: number;
      };
      const col = store.createColumn(params.boardId, {
        name: data.name,
        fieldType: data.type ?? data.fieldType ?? "text",
        settings: data.settingsJson ?? data.settings,
        position: data.position,
      });
      return created<string>(col.id);
    },
  }),

  // ─── PATCH /boards/:boardId/fields/:columnId ─────────────────────────────

  defineMockOperation<
    { boardId: string; columnId: string },
    {
      name?: string;
      fieldType?: string;
      settings?: string;
      settingsJson?: string;
      defaultValueJson?: string;
      isHidden?: boolean;
    },
    void
  >({
    id: "boards.columns.update",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.BoardFields.Update",
    } as any,
    method: "PATCH",
    route: "/boards/:boardId/fields/:columnId",
    async handle({ params, body, store }) {
      // The producer's request names the settings `settingsJson`.
      const { settingsJson, defaultValueJson, ...rest } = body ?? {};
      const updated = store.updateColumn(params.columnId, {
        ...rest,
        ...(defaultValueJson !== undefined
          ? { defaultValue: defaultValueJson }
          : {}),
        ...(settingsJson !== undefined ? { settings: settingsJson } : {}),
      });
      if (!updated) return notFound("Column not found");
      return ok<void>(undefined);
    },
  }),

  // ─── GET /boards/:boardId/fields/preview-formula ─────────────────────────

  defineMockOperation<
    { boardId: string },
    never,
    {
      state: string;
      value: unknown;
      errorCode: string | null;
      inputs: { name: string; value: { state: string; value: unknown } }[];
      subItemCount: number | null;
    }
  >({
    id: "boards.fields.previewFormula",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.BoardFields.PreviewFormula",
    } as any,
    method: "GET",
    route: "/boards/:boardId/fields/preview-formula",
    async handle({ params, request, store }) {
      if (!store.getBoard(params.boardId)) return notFound("Board not found");
      const query = new URL(request.url).searchParams;
      const expression = (query.get("expression") ?? "").trim();
      const result = (
        state: string,
        value: unknown,
        errorCode: string | null = null,
        inputs: { name: string; value: unknown }[] = [],
        subItemCount: number | null = null,
      ) =>
        ok({
          state,
          value,
          errorCode,
          inputs: inputs.map((input) => ({
            name: input.name,
            value: { state: "ok", value: input.value },
          })),
          subItemCount,
        });
      // The mock does not read fields or sub-items: every field a formula names reads 13, and an item has two
      // sub-items worth 3 and 4 (the numbers of the mockups); any other formula answers a fixed sample value.
      const rollupFunction = query.get("rollupFunction");
      if (rollupFunction) {
        const values = [3, 4];
        const sample: Record<string, number> = {
          count: 2,
          sum: 7,
          avg: 3.5,
          min: 3,
          max: 4,
        };
        return result(
          "ok",
          sample[rollupFunction] ?? 0,
          null,
          rollupFunction === "count"
            ? []
            : values.map((value) => ({ name: "Điểm", value })),
          2,
        );
      }
      if (expression === "") return result("empty", null);
      const names = [...expression.matchAll(/\[([^\]]+)\]/g)].map(
        (match) => match[1] ?? "",
      );
      const inputs = [...new Set(names)].map((name) => ({ name, value: 13 }));
      const arithmetic = expression.replace(/\[[^\]]+\]/g, "13");
      if (/^[\d\s+\-*/().]+$/.test(arithmetic)) {
        try {
          const value = Function(`"use strict";return (${arithmetic})`)();
          if (Number.isFinite(value)) return result("ok", value, null, inputs);
          return result("error", null, "divide-by-zero");
        } catch {
          return result("error", null, "invalid-definition");
        }
      }
      return result("ok", 12, null, inputs);
    },
  }),

  // ─── DELETE /boards/:boardId/fields/:columnId ────────────────────────────

  defineMockOperation<{ boardId: string; columnId: string }, never, void>({
    id: "boards.columns.delete",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.BoardFields.Delete",
    } as any,
    method: "DELETE",
    route: "/boards/:boardId/fields/:columnId",
    async handle({ params, store }) {
      // Deleting a field is board management, as on the producer.
      if (!canManageBoard(params.boardId, store)) return forbidden();
      const deleted = store.deleteColumn(params.columnId);
      if (!deleted) return notFound("Column not found");
      return ok<void>(undefined);
    },
  }),

  // ─── GET /boards/:boardId/fields/deleted ─────────────────────────────────

  defineMockOperation<{ boardId: string }, never, unknown[]>({
    id: "boards.columns.deleted",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.BoardFields.Deleted",
    } as any,
    method: "GET",
    route: "/boards/:boardId/fields/deleted",
    async handle({ params, store }) {
      // A Manager reads the list, as on the producer.
      if (!canManageBoard(params.boardId, store)) return forbidden();
      return ok(
        store.getDeletedColumns(params.boardId).map((entry) => ({
          id: entry.column.id,
          name: entry.column.name,
          // The producer names the type as its `FieldType` enum: "LongText" for the mock's `long_text`.
          fieldType: entry.column.fieldType
            .split("_")
            .map((word) => word.charAt(0).toUpperCase() + word.slice(1))
            .join(""),
          deletedAt: entry.deletedAt,
          restorableUntil: entry.restorableUntil,
          deletedBy: null,
          deletedByName: entry.deletedByName,
          valueCount: entry.valueCount,
        })),
      );
    },
  }),

  // ─── POST /boards/:boardId/fields/:fieldId/restore ───────────────────────

  defineMockOperation<
    { boardId: string; fieldId: string },
    never,
    { alreadyActive: boolean; restoredByName: string | null }
  >({
    id: "boards.columns.restore",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.BoardFields.Restore",
    } as any,
    method: "POST",
    route: "/boards/:boardId/fields/:fieldId/restore",
    async handle({ params, store }) {
      if (!canManageBoard(params.boardId, store)) return forbidden();
      const restored = store.restoreDeletedColumn(
        params.boardId,
        params.fieldId,
      );
      if (restored === "not-found") return notFound("Field not found");
      if (restored === "name-taken")
        return {
          status: 409,
          body: {
            message: "A field with this name is in use.",
            code: "work-management.field.name-taken",
            errorCode: "work-management.field.name-taken",
          },
        };
      return {
        status: 200,
        body: {
          alreadyActive: restored === "already-active",
          restoredByName: restored === "already-active" ? "Hà Nguyễn" : null,
        },
      };
    },
  }),

  // ─── POST /boards/:boardId/fields/:fieldId/move ─────────────────────────

  defineMockOperation<
    { boardId: string; fieldId: string },
    { previousSiblingId?: string | null; nextSiblingId?: string | null },
    void
  >({
    id: "boards.columns.move",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.BoardFields.Move",
    } as any,
    method: "POST",
    route: "/boards/:boardId/fields/:fieldId/move",
    async handle({ params, body, store }) {
      const data = (body ?? {}) as {
        previousSiblingId?: string | null;
        nextSiblingId?: string | null;
      };
      const moved = store.moveColumn(
        params.boardId,
        params.fieldId,
        data.previousSiblingId,
        data.nextSiblingId,
      );
      if (!moved) return notFound("Column not found");
      return ok<void>(undefined);
    },
  }),

  // ─── POST /boards/:boardId/fields/:fieldId/options ──────────────────────

  defineMockOperation<
    { boardId: string; fieldId: string },
    {
      name?: string;
      color?: string;
      category?: string | null;
      expectedVersion?: number;
    },
    string
  >({
    id: "boards.options.add",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.BoardFields.AddFieldOption",
    } as any,
    method: "POST",
    route: "/boards/:boardId/fields/:fieldId/options",
    async handle({ params, body, store, request }) {
      if (!request.headers.get("Idempotency-Key")) {
        return optionBadRequest({
          "Idempotency-Key": ["The header is required."],
        });
      }
      const data = body ?? {};
      const invalid = optionInputErrors(data);
      if (invalid) return optionBadRequest(invalid);
      if (!canWriteBoardItems(params.boardId, store)) return forbidden();
      const column = store.getColumn(params.fieldId);
      if (!column || column.boardId !== params.boardId) {
        return notFound("Field not found");
      }
      const added = store.addFieldOption(params.fieldId, {
        name: data.name!.trim(),
        color: data.color!,
        category: optionCategory(data.category),
        expectedVersion: data.expectedVersion!,
      });
      switch (added.result) {
        case "not-found":
          return notFound("Field not found");
        case "invalid":
          return optionBadRequest({
            fieldId: ["Only a Status or Select field has options."],
          });
        case "stale":
          return preconditionFailed();
        case "ok":
          return ok<string>(added.option.id);
      }
    },
  }),

  // ─── PATCH /boards/:boardId/fields/:fieldId/options/:optionId ───────────

  defineMockOperation<
    { boardId: string; fieldId: string; optionId: string },
    {
      name?: string;
      color?: string;
      category?: string | null;
      expectedVersion?: number;
    },
    void
  >({
    id: "boards.options.update",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.BoardFields.UpdateFieldOption",
    } as any,
    method: "PATCH",
    route: "/boards/:boardId/fields/:fieldId/options/:optionId",
    async handle({ params, body, store, request }) {
      if (!request.headers.get("Idempotency-Key")) {
        return optionBadRequest({
          "Idempotency-Key": ["The header is required."],
        });
      }
      const data = body ?? {};
      const invalid = optionInputErrors(data);
      if (invalid) return optionBadRequest(invalid);
      if (!canWriteBoardItems(params.boardId, store)) return forbidden();
      const column = store.getColumn(params.fieldId);
      if (!column || column.boardId !== params.boardId) {
        return notFound("Field not found");
      }
      const updated = store.updateFieldOption(params.fieldId, params.optionId, {
        name: data.name!.trim(),
        color: data.color!,
        category: optionCategory(data.category),
        expectedVersion: data.expectedVersion!,
      });
      if (updated === "not-found") return notFound("Option not found");
      if (updated === "stale") return preconditionFailed();
      return ok<void>(undefined);
    },
  }),

  // ─── DELETE /boards/:boardId/fields/:fieldId/options/:optionId ──────────

  defineMockOperation<
    { boardId: string; fieldId: string; optionId: string },
    never,
    void
  >({
    id: "boards.options.remove",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.BoardFields.RemoveFieldOption",
    } as any,
    method: "DELETE",
    route: "/boards/:boardId/fields/:fieldId/options/:optionId",
    async handle({ params, store, request }) {
      if (!request.headers.get("Idempotency-Key")) {
        return optionBadRequest({
          "Idempotency-Key": ["The header is required."],
        });
      }
      const url = new URL(request.url);
      const expectedVersion = Number(url.searchParams.get("expectedVersion"));
      if (!(expectedVersion > 0)) {
        return optionBadRequest({
          expectedVersion: ["ExpectedVersion must be a positive value."],
        });
      }
      if (!canWriteBoardItems(params.boardId, store)) return forbidden();
      const column = store.getColumn(params.fieldId);
      if (!column || column.boardId !== params.boardId) {
        return notFound("Field not found");
      }
      const removed = store.removeFieldOption(params.fieldId, params.optionId, {
        expectedVersion,
        replacementOptionId: url.searchParams.get("replacementOptionId"),
      });
      switch (removed) {
        case "not-found":
          return notFound("Option not found");
        case "stale":
          return preconditionFailed();
        case "replacement-required":
        case "replacement-invalid":
          return optionBadRequest({
            replacementOptionId: [
              removed === "replacement-required"
                ? "Items use this status. Choose the status they move to."
                : "The replacement must be another option of the same field.",
            ],
          });
        case "keeps-todo-and-done":
          return optionBadRequest({
            optionId: ["A Status field must keep a Todo and a Done option."],
          });
        case "ok":
          return noContent();
      }
    },
  }),

  // ─── POST /boards/:boardId/fields/:fieldId/options/:optionId/move ───────

  defineMockOperation<
    { boardId: string; fieldId: string; optionId: string },
    {
      expectedVersion?: number;
      previousSiblingId?: string | null;
      nextSiblingId?: string | null;
    },
    void
  >({
    id: "boards.options.move",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.BoardFields.MoveFieldOption",
    } as any,
    method: "POST",
    route: "/boards/:boardId/fields/:fieldId/options/:optionId/move",
    async handle({ params, body, store, request }) {
      if (!request.headers.get("Idempotency-Key")) {
        return optionBadRequest({
          "Idempotency-Key": ["The header is required."],
        });
      }
      const data = body ?? {};
      if (!data.expectedVersion || data.expectedVersion <= 0) {
        return optionBadRequest({
          expectedVersion: ["ExpectedVersion must be a positive value."],
        });
      }
      if (!canWriteBoardItems(params.boardId, store)) return forbidden();
      const column = store.getColumn(params.fieldId);
      if (!column || column.boardId !== params.boardId) {
        return notFound("Field not found");
      }
      const moved = store.moveFieldOption(params.fieldId, params.optionId, {
        expectedVersion: data.expectedVersion,
        previousSiblingId: data.previousSiblingId,
        nextSiblingId: data.nextSiblingId,
      });
      if (moved === "not-found") return notFound("Option not found");
      if (moved === "stale") return preconditionFailed();
      return noContent();
    },
  }),

  // ─── GET /boards/:boardId/labels ──────────────────────────────────────────

  defineMockOperation<
    { boardId: string },
    never,
    { labelId: string; name: string; color: string; version: number }[]
  >({
    id: "boards.labels.list",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.Labels.List",
    } as any,
    method: "GET",
    route: "/boards/:boardId/labels",
    async handle({ params, store }) {
      const labels = store.getBoardLabels(params.boardId);
      return ok(
        labels.map((l) => ({
          labelId: l.id,
          name: l.name,
          color: l.color,
          version: l.version ?? 1,
        })),
      );
    },
  }),

  // ─── POST /boards/:boardId/labels ─────────────────────────────────────────

  defineMockOperation<
    { boardId: string },
    { name?: string; color: string },
    string
  >({
    id: "boards.labels.create",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.Labels.Create",
    } as any,
    method: "POST",
    route: "/boards/:boardId/labels",
    async handle({ params, body, store }) {
      const data = (body ?? { color: "#1E90FF" }) as {
        name?: string;
        color: string;
      };
      const label = store.createLabel(params.boardId, data);
      return created<string>(label.id);
    },
  }),

  // ─── PATCH /labels/:labelId ───────────────────────────────

  defineMockOperation<
    { labelId: string },
    { name?: string; color?: string },
    void
  >({
    id: "boards.labels.update",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.Labels.Update",
    } as any,
    method: "PATCH",
    route: "/labels/:labelId",
    async handle({ params, body, store }) {
      const updated = store.updateLabel(params.labelId, body ?? {});
      if (!updated) return notFound("Label not found");
      return ok<void>(undefined);
    },
  }),

  // ─── DELETE /labels/:labelId ──────────────────────────────

  defineMockOperation<{ labelId: string }, never, void>({
    id: "boards.labels.delete",
    contract: {
      kind: "openapi",
      operationId: "WorkManagement.Labels.Delete",
    } as any,
    method: "DELETE",
    route: "/labels/:labelId",
    async handle({ params, store }) {
      const deleted = store.deleteLabel(params.labelId);
      if (!deleted) return notFound("Label not found");
      return ok<void>(undefined);
    },
  }),
];

/** The board's people as the producer reads them: members, or Viewers (Observer, Guest) listed apart. */
function projectBoardPeople(
  boardId: string,
  store: MockStore,
  viewers: boolean,
) {
  return store
    .getBoardMembers(boardId)
    .filter(
      (member) =>
        (member.role === "Observer" || member.role === "Guest") === viewers,
    )
    .flatMap((member) => {
      const user = store.getUser(member.userId);
      return user
        ? [
            {
              userId: member.userId,
              name: user.name,
              avatar: user.avatarUrl,
              role: member.role,
              joinedAt: member.joinedAt,
            },
          ]
        : [];
    });
}
