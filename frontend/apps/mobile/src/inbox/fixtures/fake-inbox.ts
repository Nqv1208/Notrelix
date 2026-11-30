/**
 * An in-memory Inbox backend for tests and the dev preview: the endpoints answer
 * the producer's raw shapes (so the real mappers run) and the writes change the
 * state. `failNext` makes the next write of a kind fail the way the server does.
 */
import type { WorkHost } from "@notrelix/work-management-mobile";

type NotrelixClient = WorkHost["client"];

const boardsUrl = (workspaceId: string) => `/workspaces/${workspaceId}/boards`;

export const FAKE_WORKSPACE = "ws-1";
export const OTHER_WORKSPACE = "ws-2";
export const FAKE_VIEWER = { id: "u-ha", name: "Nguyễn Thu Hà" } as const;
export const FAKE_ACCOUNT = "acc-ha";
/** Monday 12 October 2026, 11:40 local: the moment the boards are drawn at. */
export const FAKE_NOW = new Date(2026, 9, 12, 11, 40).getTime();

export type Failure = "network" | "server" | "forbidden";
export type WriteKind = "read" | "unread" | "read-all" | "snooze" | "decision";

class FakeApiError extends Error {
  constructor(
    readonly kind: string,
    readonly status: number,
  ) {
    super(kind);
  }
}
const FAILURES: Record<Failure, () => Error> = {
  network: () => new FakeApiError("network", 0),
  server: () => new FakeApiError("server", 500),
  forbidden: () => new FakeApiError("forbidden", 403),
};

export interface RawEntry {
  id: string;
  type: string;
  createdAt: string;
  unread: boolean;
  actor: { id: string; name: string } | null;
  target: {
    kind: string;
    id: string;
    key: string | null;
    title: string;
    boardId: string | null;
  };
  excerpt: string | null;
  needsReply: boolean;
  muted: boolean;
  snoozedUntil: string | null;
  approval: { requestId: string; status: string } | null;
  state: "inbox" | "done" | "snoozed";
}

const ago = (minutes: number) =>
  new Date(FAKE_NOW - minutes * 60_000).toISOString();

export function initialEntries(): RawEntry[] {
  return [
    {
      id: "n-1",
      type: "approval.requested",
      createdAt: ago(12),
      unread: true,
      actor: { id: "u-quan", name: "Trần Minh Quân" },
      target: {
        kind: "item",
        id: "it-138",
        key: "ERP-138",
        title: "Thiết lập đăng nhập một lần (SSO) cho toàn công ty",
        boardId: "b-erp",
      },
      excerpt: null,
      needsReply: false,
      muted: false,
      snoozedUntil: null,
      approval: { requestId: "ap-1", status: "Pending" },
      state: "inbox",
    },
    {
      id: "n-2",
      type: "mention.created",
      createdAt: ago(62),
      unread: true,
      actor: { id: "u-trang", name: "Lý Thu Trang" },
      target: {
        kind: "doc",
        id: "doc-1",
        key: null,
        title: "Quy trình nhập hoá đơn đầu vào",
        boardId: null,
      },
      excerpt: "chị xem giúp đề xuất 3 ngày đối chiếu…",
      needsReply: true,
      muted: false,
      snoozedUntil: null,
      approval: null,
      state: "inbox",
    },
    {
      id: "n-3",
      type: "work.item.overdue",
      createdAt: ago(125),
      unread: true,
      actor: null,
      target: {
        kind: "item",
        id: "it-142",
        key: "ERP-142",
        title: "ERP-142",
        boardId: "b-erp",
      },
      excerpt: null,
      needsReply: false,
      muted: false,
      snoozedUntil: null,
      approval: null,
      state: "inbox",
    },
    {
      id: "n-4",
      type: "work.item.assigned",
      createdAt: new Date(2026, 9, 12, 8, 12).toISOString(),
      unread: false,
      actor: { id: "u-linh", name: "Đỗ Khánh Linh" },
      target: {
        kind: "item",
        id: "it-27",
        key: "KT-27",
        title: "Đối chiếu sao kê ngân hàng tháng 9",
        boardId: "b-close",
      },
      excerpt: null,
      needsReply: false,
      muted: false,
      snoozedUntil: null,
      approval: null,
      state: "inbox",
    },
    {
      id: "n-5",
      type: "work.item.status-changed",
      createdAt: new Date(2026, 9, 11, 16, 20).toISOString(),
      unread: false,
      actor: { id: "u-phuc", name: "Lê Hoàng Phúc" },
      target: {
        kind: "item",
        id: "it-144",
        key: "ERP-144",
        title: "Kiểm thử phân hệ công nợ",
        boardId: "b-erp",
      },
      excerpt: "Đang làm",
      needsReply: false,
      muted: false,
      snoozedUntil: null,
      approval: null,
      state: "inbox",
    },
  ];
}

const BOARDS = [
  { id: "b-erp", title: "Triển khai ERP Q4" },
  { id: "b-close", title: "Đóng sổ tháng 10" },
] as const;

export interface FakeInbox {
  readonly client: NotrelixClient;
  /** Every write received, in order ("read n-1", "snooze n-2 <iso>"). */
  readonly calls: string[];
  readonly entries: RawEntry[];
  /** Unread entries of another workspace, in the summary. */
  otherUnread: number;
  /** The next write of this kind fails once. */
  failNext(kind: WriteKind, failure: Failure): void;
  /** Reads fail (all of them) until `readsFail(null)`. */
  readsFail(failure: Failure | null): void;
  /** Holds every read until `release()` (to see the loading state). */
  holdReads(): () => void;
  /** Holds every write until `release()` (to see the pending state). */
  holdWrites(): () => void;
  /** Frames the realtime stream delivers; the test pushes one. */
  readonly realtime: {
    subscribe: (
      filter: { workspaceId: string },
      listener: (envelope: { eventType: string; workspaceId: string }) => void,
    ) => () => void;
    emit: (envelope: { eventType: string; workspaceId: string }) => void;
    readonly subscriptions: number;
  };
}

export function createFakeInbox(
  seed: readonly RawEntry[] = initialEntries(),
): FakeInbox {
  const entries = seed.map((entry) => ({ ...entry }));
  const calls: string[] = [];
  const failures = new Map<WriteKind, Failure>();
  let readFailure: Failure | null = null;
  let readGate: Promise<void> | null = null;
  let writeGate: Promise<void> | null = null;
  const listeners = new Set<
    (envelope: { eventType: string; workspaceId: string }) => void
  >();
  const fake: { otherUnread: number } = { otherUnread: 0 };

  const unread = () =>
    entries.filter((e) => e.state === "inbox" && e.unread).length;

  const get = async (url: string): Promise<unknown> => {
    if (readGate) await readGate;
    if (readFailure) throw FAILURES[readFailure]();
    if (url === "/inbox/summary")
      return {
        perWorkspace: [
          { workspaceId: FAKE_WORKSPACE, unread: unread() },
          { workspaceId: OTHER_WORKSPACE, unread: fake.otherUnread },
        ],
        total: unread() + fake.otherUnread,
      };
    if (url.startsWith(`/workspaces/${FAKE_WORKSPACE}/inbox`)) {
      const state = /[?&]state=(\w+)/.exec(url)?.[1] ?? "inbox";
      return {
        items: entries
          .filter((entry) => entry.state === state)
          .map(({ state: _state, ...raw }) => raw),
        nextCursor: null,
      };
    }
    if (url === boardsUrl(FAKE_WORKSPACE))
      return BOARDS.map((board) => ({ ...board }));
    throw new FakeApiError("not_found", 404);
  };

  const take = async (kind: WriteKind) => {
    if (writeGate) await writeGate;
    const failure = failures.get(kind);
    if (failure) {
      failures.delete(kind);
      throw FAILURES[failure]();
    }
  };
  const byId = (id: string) => entries.find((entry) => entry.id === id);

  const post = async (url: string, body?: unknown): Promise<void> => {
    const entry = /\/inbox\/([^/]+)\/(read|unread|snooze)$/.exec(url);
    if (entry) {
      const [, id, action] = entry as unknown as [string, string, WriteKind];
      await take(action);
      const target = byId(id);
      if (action === "read" && target) target.unread = false;
      if (action === "unread" && target) target.unread = true;
      if (action === "snooze" && target) {
        target.state = "snoozed";
        target.snoozedUntil = (body as { until: string }).until;
      }
      calls.push(
        action === "snooze"
          ? `snooze ${id} ${(body as { until: string }).until}`
          : `${action} ${id}`,
      );
      return;
    }
    if (url.endsWith("/inbox/read-all")) {
      await take("read-all");
      for (const e of entries) e.unread = false;
      calls.push("read-all");
      return;
    }
    const decision = /\/approvals\/([^/]+)\/decision$/.exec(url);
    if (decision) {
      await take("decision");
      const { decision: verdict } = body as { decision: string };
      const target = entries.find((e) => e.approval?.requestId === decision[1]);
      if (target?.approval)
        target.approval.status =
          verdict === "approve" ? "Approved" : "Rejected";
      calls.push(`${verdict} ${decision[1]}`);
      return;
    }
    throw new FakeApiError("not_found", 404);
  };

  const client = {
    api: { get, post, patch: post, put: post, delete: post },
    endpoints: { boards: { listByWorkspaceId: boardsUrl } },
  } as unknown as NotrelixClient;

  return {
    client,
    calls,
    entries,
    get otherUnread() {
      return fake.otherUnread;
    },
    set otherUnread(value: number) {
      fake.otherUnread = value;
    },
    failNext: (kind, failure) => void failures.set(kind, failure),
    readsFail: (failure) => {
      readFailure = failure;
    },
    holdReads() {
      let release!: () => void;
      readGate = new Promise<void>((resolve) => {
        release = () => {
          readGate = null;
          resolve();
        };
      });
      return release;
    },
    holdWrites() {
      let release!: () => void;
      writeGate = new Promise<void>((resolve) => {
        release = () => {
          writeGate = null;
          resolve();
        };
      });
      return release;
    },
    realtime: {
      subscribe: (_filter, listener) => {
        listeners.add(listener);
        return () => void listeners.delete(listener);
      },
      emit: (envelope) => listeners.forEach((listener) => listener(envelope)),
      get subscriptions() {
        return listeners.size;
      },
    },
  };
}
