/**
 * An in-memory Work Management backend for tests and the dev preview: the
 * feed endpoints answer raw DTOs (so the real mappers run), the item services
 * answer domain objects. Writes change the state; `failNext` makes the next
 * write of a kind fail the way the server does (412, network, 403, 404).
 */
import { endpoints, type NotrelixClient } from "@notrelix/contracts";
import type {
  Board,
  Card,
  CardActivity,
  CardDetail,
  CardFile,
  CardMember,
  CardUpdate,
  FieldDefinition,
} from "@notrelix/work-management-core";
import type {
  ItemLinkDto,
  WorkManagementServices,
} from "@notrelix/work-management-state";

export const FAKE_WORKSPACE = "ws-1";
export const FAKE_VIEWER = { id: "u-ha", name: "Nguyễn Thu Hà" } as const;
/** Monday 12 October 2026, 09:30 local: the day the boards are drawn on. */
export const FAKE_NOW = new Date(2026, 9, 12, 9, 30).getTime();

export type FailureKind =
  "complete" | "due" | "status" | "assignee" | "comment" | "follow";
export type Failure = "conflict" | "network" | "forbidden" | "server";

interface FeedItem {
  id: string;
  boardId: string;
  key: string;
  name: string;
  dueAt: string | null;
  priority: string | null;
  bucket: "todo" | "doing" | "review" | "done";
  version: number;
}

const local = (y: number, m: number, d: number, h = 0, min = 0) =>
  new Date(y, m, d, h, min).toISOString();

const BOARDS = [
  { id: "b-erp", title: "Triển khai ERP Q4", spaceId: "sp-tech" },
  { id: "b-close", title: "Đóng sổ tháng 10", spaceId: "sp-acc" },
  { id: "b-launch", title: "Ra mắt sản phẩm Q4", spaceId: "sp-mkt" },
  { id: "b-support", title: "Hỗ trợ nội bộ", spaceId: "sp-tech" },
] as const;

const PEOPLE = [
  { userId: "u-quan", name: "Trần Minh Quân" },
  { userId: "u-ha", name: "Nguyễn Thu Hà" },
  { userId: "u-phuc", name: "Lê Hoàng Phúc" },
  { userId: "u-hang", name: "Phạm Thu Hằng" },
] as const;

/** Who holds which item on the board, and the small facts a Kanban card draws. */
const BOARD_FACTS: Record<
  string,
  {
    who: readonly (typeof PEOPLE)[number]["userId"][];
    checklist?: { done: number; total: number };
    comments?: number;
  }
> = {
  "it-142": { who: ["u-quan"], checklist: { done: 2, total: 5 }, comments: 3 },
  "it-144": { who: ["u-ha"] },
  "it-138": { who: ["u-quan"] },
  "it-149": { who: ["u-phuc"], checklist: { done: 1, total: 4 }, comments: 1 },
  "it-146": { who: ["u-hang"], comments: 2 },
  "it-150": { who: ["u-ha"] },
  "it-147": { who: ["u-phuc"] },
  "it-130": { who: ["u-quan"] },
  "it-131": { who: ["u-hang"] },
};

const STATUS_OPTIONS = [
  { id: "st-todo", label: "Cần làm", color: "gray", category: "todo" },
  { id: "st-doing", label: "Đang làm", color: "blue", category: "in_progress" },
  { id: "st-review", label: "Chờ duyệt", color: "amber", category: "review" },
  { id: "st-done", label: "Hoàn thành", color: "green", category: "done" },
] as const;

const FIELDS: FieldDefinition[] = [
  {
    id: "f-status",
    boardId: "b-erp",
    name: "Trạng thái",
    fieldType: "select",
    semanticRole: "status",
    options: STATUS_OPTIONS.map((o) => ({ ...o })),
    position: 0,
    isHidden: false,
    isSystemField: true,
  },
  {
    id: "f-module",
    boardId: "b-erp",
    name: "Phân hệ",
    fieldType: "select",
    options: [{ id: "m-acc", label: "Kế toán", color: "blue" }],
    position: 1,
    isHidden: false,
    isSystemField: false,
  },
  {
    id: "f-hours",
    boardId: "b-erp",
    name: "Ước lượng",
    fieldType: "number",
    unit: "giờ",
    options: [],
    position: 2,
    isHidden: false,
    isSystemField: false,
  },
  {
    id: "f-owner",
    boardId: "b-erp",
    name: "Người duyệt",
    fieldType: "person",
    options: [],
    position: 3,
    isHidden: false,
    isSystemField: false,
  },
  {
    id: "f-note",
    boardId: "b-erp",
    name: "Ghi chú",
    fieldType: "text",
    options: [],
    position: 4,
    isHidden: false,
    isSystemField: false,
  },
];

const member = (p: (typeof PEOPLE)[number]): CardMember => ({
  id: `cm-${p.userId}`,
  userId: p.userId,
  name: p.name,
  initials: p.name
    .split(" ")
    .slice(-2)
    .map((w) => w[0])
    .join(""),
  color: "blue",
});

function initialFeed(): FeedItem[] {
  return [
    {
      id: "it-142",
      boardId: "b-erp",
      key: "ERP-142",
      name: "Chuyển dữ liệu khách hàng từ hệ thống cũ sang ERP",
      dueAt: local(2026, 9, 9),
      priority: "Khẩn",
      bucket: "doing",
      version: 4,
    },
    {
      id: "it-144",
      boardId: "b-erp",
      key: "ERP-144",
      name: "Kiểm thử phân hệ công nợ với số liệu tháng 9",
      dueAt: local(2026, 9, 12),
      priority: "Cao",
      bucket: "todo",
      version: 2,
    },
    {
      id: "it-27",
      boardId: "b-close",
      key: "KT-27",
      name: "Đối chiếu sao kê ngân hàng tháng 9",
      dueAt: local(2026, 9, 12, 17, 0),
      priority: "Cao",
      bucket: "doing",
      version: 3,
    },
    {
      id: "it-138",
      boardId: "b-erp",
      key: "ERP-138",
      name: "Thiết lập đăng nhập một lần (SSO) cho toàn công ty",
      dueAt: local(2026, 9, 12),
      priority: "Thấp",
      bucket: "review",
      version: 6,
    },
    {
      id: "it-18",
      boardId: "b-launch",
      key: "MK-18",
      name: "Góp ý nội dung trang giới thiệu sản phẩm mới",
      dueAt: local(2026, 9, 14),
      priority: "Thấp",
      bucket: "todo",
      version: 1,
    },
    {
      id: "it-31",
      boardId: "b-close",
      key: "KT-31",
      name: "Đóng sổ tháng 10",
      dueAt: local(2026, 9, 16),
      priority: "Trung bình",
      bucket: "todo",
      version: 1,
    },
    {
      id: "it-90",
      boardId: "b-support",
      key: "HT-90",
      name: "Rà soát quyền truy cập thư mục dùng chung",
      dueAt: null,
      priority: null,
      bucket: "todo",
      version: 1,
    },
  ];
}

/** Items that are on the ERP board but not on the member's My work (someone else's, or done). */
function initialBoardOnly(): FeedItem[] {
  const item = (
    id: string,
    key: string,
    name: string,
    bucket: FeedItem["bucket"],
    dueAt: string | null,
    priority: string | null = null,
  ): FeedItem => ({
    id,
    boardId: "b-erp",
    key,
    name,
    dueAt,
    priority,
    bucket,
    version: 1,
  });
  return [
    item(
      "it-149",
      "ERP-149",
      "Tối ưu truy vấn báo cáo công nợ",
      "doing",
      local(2026, 9, 15),
      "Cao",
    ),
    item(
      "it-146",
      "ERP-146",
      "Đồng bộ danh mục sản phẩm sang kho",
      "doing",
      local(2026, 9, 16),
    ),
    item(
      "it-150",
      "ERP-150",
      "Cấu hình máy in hoá đơn cho chi nhánh Đà Nẵng",
      "todo",
      local(2026, 9, 20),
    ),
    item(
      "it-147",
      "ERP-147",
      "Cấu hình phân quyền theo vai trò cho Kế toán",
      "todo",
      null,
    ),
    item(
      "it-130",
      "ERP-130",
      "Khảo sát quy trình mua hàng",
      "done",
      local(2026, 9, 2),
    ),
    item(
      "it-131",
      "ERP-131",
      "Chốt phạm vi giai đoạn 1",
      "done",
      local(2026, 9, 5),
    ),
  ];
}

const STATUS_OF: Record<
  FeedItem["bucket"],
  { optionId: string; label: string }
> = {
  todo: { optionId: "st-todo", label: "Cần làm" },
  doing: { optionId: "st-doing", label: "Đang làm" },
  review: { optionId: "st-review", label: "Chờ duyệt" },
  done: { optionId: "st-done", label: "Hoàn thành" },
};

export class FakeApiError extends Error {
  constructor(
    readonly kind: string,
    readonly status: number,
  ) {
    super(kind);
  }
}

const FAILURES: Record<Failure, () => Error> = {
  conflict: () => new FakeApiError("conflict", 412),
  network: () => new FakeApiError("network", 0),
  forbidden: () => new FakeApiError("forbidden", 403),
  server: () => new FakeApiError("server", 500),
};

export type SharingMode = "workspace" | "private" | "forbidden" | "error";

export interface FakeWork {
  readonly client: NotrelixClient;
  readonly services: WorkManagementServices;
  /** Every write received, in order ("complete it-144", "due it-144 …"). */
  readonly calls: string[];
  readonly feed: FeedItem[];
  /** Items on the ERP board that My work does not list. */
  readonly boardOnly: FeedItem[];
  /** Who follows which item (`follow it-142 true` is logged in `calls`). */
  readonly following: Set<string>;
  /** The caller's level on every board (viewer reads only). */
  setLevel(level: "viewer" | "commenter" | "editor" | "manager"): void;
  /** What the sharing read answers. */
  setSharing(mode: SharingMode): void;
  /**
   * The server pages the "Đang làm" lane: the board read brings 3 of its 5 items, "Hiện thêm 2 việc" reads the
   * rest; `failPage` makes that read fail once.
   */
  pageDoingLane(options?: { failPage?: boolean }): void;
  readonly detail: Map<string, CardDetail>;
  readonly comments: CardUpdate[];
  /** The next write of this kind fails once. */
  failNext(kind: FailureKind, failure: Failure): void;
  /** Reads fail (all of them) until `readsFail(null)`. */
  readsFail(failure: Failure | null): void;
  /** Makes item reads answer with this failure only. */
  itemReadFails(failure: Failure | null): void;
  /** Holds every write until `release()` (to see the pending state). */
  hold(): () => void;
  /** Holds every read until `release()` (to see the loading state). */
  holdReads(): () => void;
  fileList: CardFile[];
  linkList: ItemLinkDto[];
  history: CardActivity[];
}

export function createFakeWork(): FakeWork {
  const feed = initialFeed();
  const boardOnly = initialBoardOnly();
  const following = new Set<string>();
  let level: "viewer" | "commenter" | "editor" | "manager" = "manager";
  let sharing: SharingMode = "workspace";
  let paged: { failPage: boolean; loaded: boolean } | null = null;
  const calls: string[] = [];
  const failures = new Map<FailureKind, Failure>();
  let readFailure: Failure | null = null;
  let itemReadFailure: Failure | null = null;
  let gate: Promise<void> | null = null;
  let readGate: Promise<void> | null = null;

  const detail = new Map<string, CardDetail>();
  const detailOf = (item: FeedItem): CardDetail => {
    const known = detail.get(item.id);
    if (known) return known;
    const card = {
      id: item.id,
      listId: "g-1",
      boardId: item.boardId,
      workspaceId: FAKE_WORKSPACE,
      title: item.name,
      descriptionMd:
        "Chuyển 48.200 hồ sơ khách hàng từ phần mềm bán hàng cũ. Giữ nguyên mã khách hàng, gộp bản ghi trùng theo mã số thuế, đối chiếu công nợ đầu kỳ với phòng Kế toán trước khi chốt.",
      position: 0,
      status: STATUS_OF[item.bucket].optionId,
      statusOptionId: STATUS_OF[item.bucket].optionId,
      dueAt: item.dueAt,
      dueDate: item.dueAt ?? undefined,
      isArchived: false,
      isDeleted: false,
      members: [member(PEOPLE[0])],
      labels: [
        { id: "l-1", name: "Dữ liệu", color: "blue" },
        { id: "l-2", name: "Chuyển đổi", color: "gray" },
      ],
      checklists: [],
      fieldValues: { "f-module": "m-acc", "f-hours": 40 },
      _count: { comments: 3, attachments: 2, checklistItems: 0 },
      createdAt: local(2026, 9, 1),
      version: item.version,
      itemKey: item.key,
      boardTitle: BOARDS.find((b) => b.id === item.boardId)?.title ?? "",
      watchers: [],
      isWatched: false,
      updates: [],
      files: [],
      activity: [],
    } satisfies CardDetail;
    detail.set(item.id, card);
    return card;
  };

  const comments: CardUpdate[] = [
    {
      id: "c-1",
      cardId: "it-142",
      author: member(PEOPLE[2]),
      body: "Em đối chiếu xong 200 khách lớn nhất, lệch 2 khách do trùng mã số thuế.",
      mentionUserIds: [],
      attachmentIds: [],
      createdAt: local(2026, 9, 12, 8, 5),
    },
    {
      id: "c-2",
      cardId: "it-142",
      author: member(PEOPLE[0]),
      body: "@Nguyễn Thu Hà chị xem giúp bước gộp bản ghi trùng trước khi mình chốt.",
      mentionUserIds: ["u-ha"],
      attachmentIds: [],
      createdAt: local(2026, 9, 12, 8, 12),
    },
  ];
  const fileList: CardFile[] = [
    {
      id: "a-1",
      cardId: "it-142",
      name: "Ke-hoach-chuyen-doi.pdf",
      size: 2_516_582,
      contentType: "application/pdf",
      url: "",
      source: "upload",
      kind: "file",
      createdBy: member(PEOPLE[0]),
      createdAt: local(2026, 9, 5),
    },
  ];
  const linkList: ItemLinkDto[] = [];
  const history: CardActivity[] = [
    {
      id: "h-1",
      cardId: "it-142",
      actor: "Trần Minh Quân",
      action: "đổi hạn chót",
      verb: "đổi Hạn chót",
      detail: { kind: "diff", from: "12/10", to: "09/10" },
      createdAt: local(2026, 9, 12, 8, 6),
    },
  ];

  const take = async (kind: FailureKind) => {
    if (gate) await gate;
    const failure = failures.get(kind);
    if (failure) {
      failures.delete(kind);
      throw FAILURES[failure]();
    }
  };
  const everyItem = () => [...feed, ...boardOnly];
  const bump = (id: string) => {
    const item = everyItem().find((i) => i.id === id);
    if (item) item.version += 1;
    const card = detail.get(id);
    if (card && item) detail.set(id, { ...card, version: item.version });
  };

  const rawFeed = () => ({
    items: feed
      .filter((i) => i.bucket !== "done")
      .map((i) => ({
        id: i.id,
        boardId: i.boardId,
        groupId: "g-1",
        key: i.key,
        name: i.name,
        dueAt: i.dueAt,
        updatedAt: local(2026, 9, 11),
        version: i.version,
        status: { ...STATUS_OF[i.bucket], bucket: i.bucket },
        priority: i.priority ? { label: i.priority } : null,
        relations:
          i.bucket === "review" ? ["assigned", "approver"] : ["assigned"],
      })),
    done: [],
    waiting: [],
    departments: {},
  });

  const rawHome = () => ({
    replies: [
      {
        id: "r-1",
        kind: "approval",
        actor: { id: "u-quan", name: "Trần Minh Quân" },
        createdAt: new Date(FAKE_NOW - 12 * 60_000).toISOString(),
        text: "",
        target: {
          kind: "item",
          id: "it-138",
          boardId: "b-erp",
          key: "ERP-138",
          title: "Thiết lập đăng nhập một lần (SSO) cho toàn công ty",
        },
      },
      {
        id: "r-2",
        kind: "mention",
        actor: { id: "u-phuc", name: "Lê Hoàng Phúc" },
        createdAt: new Date(FAKE_NOW - 3 * 3_600_000).toISOString(),
        text: "",
        target: {
          kind: "item",
          id: "it-142",
          boardId: "b-erp",
          key: "ERP-142",
          title: "Chuyển dữ liệu khách hàng",
        },
      },
    ],
    events: [],
    summary: { approvalsPending: 1, mentionsUnread: 1 },
  });

  const rawSharing = (isPrivate: boolean) => ({
    version: 3,
    visibility: isPrivate ? "Private" : "Workspace",
    spaceName: isPrivate ? null : "Công nghệ",
    spacePeople: 12,
    canManage: true,
    canAssignOwner: true,
    entriesDisclosed: true,
    peopleCount: 4,
    guestCount: 1,
    entries: [
      {
        id: "u-quan",
        kind: "person",
        name: "Trần Minh Quân",
        level: "manager",
        source: "member",
        memberRole: "Owner",
        owner: true,
      },
      {
        id: "u-ha",
        kind: "person",
        name: "Nguyễn Thu Hà",
        you: true,
        level: "editor",
        source: "member",
        memberRole: "Member",
      },
      {
        id: "u-phuc",
        kind: "person",
        name: "Lê Hoàng Phúc",
        level: "commenter",
        source: "grant",
      },
      {
        id: "g-1",
        kind: "guest",
        name: "khach@abc.vn",
        level: "viewer",
        source: "grant",
      },
    ],
    log: [],
    privateImpact: null,
  });

  const get = async (url: string): Promise<unknown> => {
    if (readGate) await readGate;
    if (readFailure) throw FAILURES[readFailure]();
    if (url.endsWith("/my-work/extended")) return rawFeed();
    if (url.endsWith("/home/feed")) return rawHome();
    if (url === endpoints.boards.listByWorkspaceId(FAKE_WORKSPACE))
      return BOARDS.map((b) => ({
        ...b,
        visibility: "workspace",
        canAddItems: true,
      }));
    if (url.startsWith(endpoints.workspaces.spaceTree(FAKE_WORKSPACE)))
      return {
        items: [
          {
            id: "sp-tech",
            name: "Công nghệ",
            spaceType: "Department",
            visibility: "Private",
            position: "a",
          },
          {
            id: "sp-acc",
            name: "Kế toán",
            spaceType: "Department",
            visibility: "Workspace",
            position: "b",
          },
          {
            id: "sp-mkt",
            name: "Marketing",
            spaceType: "Department",
            visibility: "Workspace",
            position: "c",
          },
        ],
        nextCursor: null,
      };
    if (url === endpoints.boards.sharing("b-erp")) {
      if (sharing === "forbidden") throw FAILURES.forbidden();
      if (sharing === "error") throw FAILURES.server();
      return rawSharing(sharing === "private");
    }
    if (/\/boards\/[^/]+\/full/.test(url))
      return {
        id: "b-erp",
        title: "Triển khai ERP Q4",
        background: "blue",
        visibility: "workspace",
        columns: [],
        lists: [{ id: "g-1", name: "Việc cần làm", isArchived: false }],
        members: [],
      };
    throw new FakeApiError("not_found", 404);
  };
  const write =
    (kind: FailureKind, log: string, after?: () => void) => async () => {
      await take(kind);
      calls.push(log);
      after?.();
      return { version: undefined };
    };
  const byId = (id: string) => everyItem().find((i) => i.id === id);
  const post = async (url: string, body?: unknown) => {
    const complete = /\/board-items\/([^/]+)\/complete$/.exec(url);
    if (complete) {
      return write("complete", `complete ${complete[1]}`, () => {
        const item = byId(complete[1]!);
        if (item) item.bucket = "done";
        bump(complete[1]!);
      })();
    }
    if (/\/boards\/[^/]+\/items$/.test(url)) {
      const id = `it-new-${calls.length}`;
      const { title } = body as { title: string };
      feed.push({
        id,
        boardId: /\/boards\/([^/]+)\/items$/.exec(url)![1]!,
        key: "ERP-200",
        name: title,
        dueAt: null,
        priority: null,
        bucket: "todo",
        version: 1,
      });
      calls.push(`create ${title}`);
      return { id, version: 1 };
    }
    if (/\/assignees$/.test(url)) return { version: 2 };
    throw new FakeApiError("not_found", 404);
  };
  const patch = async (url: string, body?: unknown) => {
    const due = /\/board-items\/([^/]+)\/due-date$/.exec(url);
    if (due) {
      const { dueDate } = body as { dueDate: string | null };
      return write("due", `due ${due[1]} ${dueDate}`, () => {
        const item = byId(due[1]!);
        if (item) item.dueAt = dueDate;
        bump(due[1]!);
      })();
    }
    const status = /\/board-items\/([^/]+)\/status$/.exec(url);
    if (status) {
      calls.push(`status ${status[1]} ${(body as { status: string }).status}`);
      return { version: 2 };
    }
    return { version: 2 };
  };

  const client = {
    api: { get, post, patch, put: patch, delete: async () => ({ version: 2 }) },
    endpoints,
  } as unknown as NotrelixClient;

  const itemRead = async (id: string) => {
    if (readGate) await readGate;
    if (gate) await gate;
    if (itemReadFailure) throw FAILURES[itemReadFailure]();
    const item = byId(id);
    if (!item) throw new FakeApiError("not_found", 404);
    return item;
  };

  const cardOf = (item: FeedItem): Card => {
    const facts = BOARD_FACTS[item.id];
    const option = STATUS_OF[item.bucket];
    return {
      id: item.id,
      listId: "g-1",
      boardId: item.boardId,
      workspaceId: FAKE_WORKSPACE,
      title: item.name,
      position: 0,
      status: option.optionId,
      statusOptionId: option.optionId,
      statusCategory: item.bucket === "doing" ? "in_progress" : item.bucket,
      priority:
        item.priority === "Khẩn"
          ? "urgent"
          : item.priority === "Cao"
            ? "high"
            : item.priority === "Trung bình"
              ? "medium"
              : item.priority === "Thấp"
                ? "low"
                : undefined,
      dueAt: item.dueAt,
      dueDate: item.dueAt ?? undefined,
      isArchived: false,
      isDeleted: false,
      members: PEOPLE.filter((p) => facts?.who.includes(p.userId)).map(member),
      labels: [],
      checklists: [],
      fieldValues: {},
      checklistProgress: facts?.checklist ?? null,
      _count: {
        comments: facts?.comments ?? 0,
        attachments: 0,
        checklistItems: facts?.checklist?.total ?? 0,
      },
      createdAt: local(2026, 9, 1),
      version: item.version,
      itemKey: item.key,
    };
  };

  const PAGED_EXTRA: FeedItem[] = [
    {
      id: "it-160",
      boardId: "b-erp",
      key: "ERP-160",
      name: "Rà soát hợp đồng nhà cung cấp",
      dueAt: null,
      priority: null,
      bucket: "doing",
      version: 1,
    },
    {
      id: "it-161",
      boardId: "b-erp",
      key: "ERP-161",
      name: "Lập kế hoạch đào tạo người dùng",
      dueAt: null,
      priority: null,
      bucket: "doing",
      version: 1,
    },
  ];

  /** Paging of the Status lanes while `pageDoingLane` is on. */
  const pagingOf = (items: readonly FeedItem[]) => {
    const total = (bucket: FeedItem["bucket"]) =>
      items.filter((i) => i.bucket === bucket).length +
      (bucket === "doing" ? PAGED_EXTRA.length : 0);
    const lane = (bucket: FeedItem["bucket"]) => ({
      total: total(bucket),
      filteredTotal: total(bucket),
      nextCursor: bucket === "doing" && !paged?.loaded ? "c-1" : null,
      baseLoaded: items.filter((i) => i.bucket === bucket).length,
    });
    return {
      lanes: {
        "st-todo": lane("todo"),
        "st-doing": lane("doing"),
        "st-review": lane("review"),
        "st-done": lane("done"),
      },
      totalItems: items.length + PAGED_EXTRA.length,
      filteredTotal: items.length + PAGED_EXTRA.length,
      criteria: { filter: "", sort: "" },
    };
  };

  const fullBoard = (boardId: string) => {
    const items = everyItem().filter((item) => item.boardId === boardId);
    return fullBoardOf(boardId, items);
  };

  const fullBoardOf = (boardId: string, items: readonly FeedItem[]) => ({
    ...(paged ? { paging: pagingOf(items) } : {}),
    board: {
      id: boardId,
      workspaceId: FAKE_WORKSPACE,
      title: BOARDS.find((b) => b.id === boardId)?.title ?? "",
      background: { type: "color", value: "blue" },
      visibility: "workspace",
      isArchived: false,
      fieldDefinitions: FIELDS,
      members: PEOPLE.map((p) => ({
        id: `bm-${p.userId}`,
        userId: p.userId,
        name: p.name,
        initials: "",
        role: p.userId === "u-quan" ? "owner" : "editor",
        color: "blue",
      })),
      createdAt: local(2026, 9, 1),
    } satisfies Board,
    groups: [
      {
        id: "g-1",
        name: "Việc cần làm",
        position: 0,
        cards: items.map(cardOf),
      },
    ],
    fieldDefinitions: FIELDS,
  });

  const services = {
    cards: {
      getCard: async (id: string) => detailOf(await itemRead(id)),
      updateStatus: async (id: string, optionId: string) => {
        await take("status");
        calls.push(`status ${id} ${optionId}`);
        const item = byId(id);
        if (item)
          item.bucket =
            (Object.entries(STATUS_OF).find(
              ([, v]) => v.optionId === optionId,
            )?.[0] as FeedItem["bucket"]) ?? item.bucket;
        if (item)
          detail.set(id, {
            ...detailOf(item),
            status: optionId,
            statusOptionId: optionId,
          });
        bump(id);
        return { version: byId(id)?.version };
      },
      updateCard: async (
        id: string,
        patchBody: { dueDate?: string | null },
      ) => {
        await take("due");
        calls.push(`due ${id} ${patchBody.dueDate}`);
        const item = byId(id);
        if (item) {
          item.dueAt = patchBody.dueDate ?? null;
          detail.set(id, {
            ...detailOf(item),
            dueAt: item.dueAt,
            dueDate: item.dueAt ?? undefined,
          });
        }
        bump(id);
      },
      setAssignees: async (id: string, next: readonly string[]) => {
        await take("assignee");
        calls.push(`assignees ${id} ${next.join(",")}`);
        const item = byId(id);
        if (item)
          detail.set(id, {
            ...detailOf(item),
            members: PEOPLE.filter((p) => next.includes(p.userId)).map(member),
          });
        bump(id);
        return byId(id)?.version ?? 0;
      },
      getCardFiles: async () => fileList,
      getCardActivity: async () => history,
    },
    comments: {
      getCardUpdatesPage: async () => ({ items: comments, nextCursor: null }),
      createCardUpdate: async (input: { body: string; cardId: string }) => {
        await take("comment");
        calls.push(`comment ${input.body}`);
        comments.push({
          id: `c-${comments.length + 1}`,
          cardId: input.cardId,
          author: member(PEOPLE[1]),
          body: input.body,
          mentionUserIds: [],
          attachmentIds: [],
          createdAt: new Date(FAKE_NOW).toISOString(),
        });
      },
    },
    itemExtras: {
      getLinks: async () => linkList,
      getFollowing: async (id: string) => ({
        following: following.has(id),
        followers: [],
      }),
      setFollowing: async (id: string, next: boolean) => {
        await take("follow");
        calls.push(`follow ${id} ${next}`);
        if (next) following.add(id);
        else following.delete(id);
      },
    },
    access: {
      getBoardAccess: async (boardId: string) => ({
        boardId,
        version: 1,
        myLevel: level,
        mySource: { kind: "member", grantedBy: null },
        peopleCount: PEOPLE.length,
        guestCount: 0,
        peopleCountComplete: true,
        sources: [],
      }),
    },
    boards: {
      getFullBoard: async (boardId: string) => {
        if (readGate) await readGate;
        if (readFailure) throw FAILURES[readFailure]();
        const boardKnown = BOARDS.some((b) => b.id === boardId);
        if (!boardKnown) throw new FakeApiError("not_found", 404);
        return fullBoard(boardId);
      },
      getLanePage: async () => {
        if (readGate) await readGate;
        if (paged?.failPage) {
          paged.failPage = false;
          throw FAILURES.server();
        }
        if (paged) paged.loaded = true;
        return {
          cards: PAGED_EXTRA.map((item) => ({
            groupId: "g-1",
            card: cardOf(item),
          })),
          total: 5,
          filteredTotal: 5,
          nextCursor: null,
        };
      },
    },
  } as unknown as WorkManagementServices;

  return {
    client,
    services,
    calls,
    feed,
    boardOnly,
    following,
    setLevel: (next) => {
      level = next;
    },
    setSharing: (mode) => {
      sharing = mode;
    },
    pageDoingLane: (options) => {
      paged = { failPage: options?.failPage === true, loaded: false };
    },
    detail,
    comments,
    fileList,
    linkList,
    history,
    failNext: (kind, failure) => void failures.set(kind, failure),
    readsFail: (failure) => {
      readFailure = failure;
    },
    itemReadFails: (failure) => {
      itemReadFailure = failure;
    },
    holdReads: () => {
      let release!: () => void;
      readGate = new Promise<void>((resolve) => {
        release = () => {
          readGate = null;
          resolve();
        };
      });
      return release;
    },
    hold: () => {
      let release!: () => void;
      gate = new Promise<void>((resolve) => {
        release = () => {
          gate = null;
          resolve();
        };
      });
      return release;
    },
  };
}
