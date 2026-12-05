/**
 * An in-memory Chat backend for the screen tests: the REST routes the hooks
 * call answer wire-shaped DTOs, writes change the state, `failNext` makes the
 * next write of a kind fail the way the server does, and `emit` plays a
 * realtime frame. The board's conversation ("erp-q4") is the data.
 */
import type {
  ChatApiClient,
  ChatCall,
  ChatChannel,
  ChatConversation,
  ChatEndpoints,
  ChatMessage,
  ChatUnreadRow,
} from "@notrelix/features-chat/core";
import type { ChatRealtime } from "../host/use-chat-realtime";
import type { ChatPerson } from "../model/composer-model";

export const FAKE_WORKSPACE = "ws-1";
export const FAKE_VIEWER = { id: "u-ha", name: "Nguyễn Thu Hà" } as const;
/** Monday 12 October 2026, 10:30 local. */
export const FAKE_NOW = new Date(2026, 9, 12, 10, 30).getTime();
export const SPACE = "sp-erp";

export const PEOPLE: readonly ChatPerson[] = [
  { userId: "u-hang", name: "Phạm Thu Hằng", jobTitle: "Quản lý dự án" },
  { userId: "u-linh", name: "Đỗ Khánh Linh", jobTitle: "Kế toán trưởng" },
  { userId: "u-quan", name: "Trần Minh Quân", jobTitle: "Trưởng nhóm ERP" },
  { userId: "u-ha", name: "Nguyễn Thu Hà", jobTitle: "Kế toán" },
  { userId: "u-phuc", name: "Lê Hoàng Phúc", jobTitle: "Kỹ sư dữ liệu" },
  { userId: "u-trang", name: "Lý Thu Trang", jobTitle: "Phân tích nghiệp vụ" },
];

const at = (h: number, m: number, day = 12) =>
  new Date(2026, 9, day, h, m).toISOString();

export const endpoints: ChatEndpoints = {
  chat: new Proxy(
    {},
    {
      // Every endpoint is "<name>|<arg>|<arg>": the router reads the name back.
      get:
        (_target, name: string) =>
        (...args: string[]) =>
          `/${name}/${args.join("/")}`,
    },
  ) as ChatEndpoints["chat"],
};

export type FailKind =
  "send" | "edit" | "delete" | "reaction" | "reply" | "read";
export type Failure = "network" | "stale" | "server" | "rate-limited";

function failure(kind: Failure) {
  const status = {
    network: undefined,
    stale: 412,
    server: 500,
    "rate-limited": 429,
  }[kind];
  return Object.assign(new Error(kind), {
    status,
    kind: kind === "network" ? "network" : "http",
    code: kind === "stale" ? "common.precondition-failed" : undefined,
  });
}

function message(
  id: string,
  sequence: number,
  authorId: string,
  content: string,
  when: string,
  extra: Partial<ChatMessage> = {},
): ChatMessage {
  return {
    id,
    spaceId: SPACE,
    sequence,
    kind: "user",
    authorId,
    content,
    clientMessageId: null,
    replyToId: null,
    edited: false,
    deleted: false,
    createdAt: when,
    editedAt: null,
    deletedAt: null,
    version: 1,
    ...extra,
  };
}

export function createFakeChat() {
  const channels: ChatChannel[] = [
    {
      id: SPACE,
      name: "erp-q4",
      topic: "Triển khai ERP quý 4",
      kind: "channel_public",
      groupId: null,
      position: 0,
      isArchived: false,
      isMember: true,
      role: "member",
      notificationLevel: "all",
      version: 1,
      createdAt: at(8, 0, 1),
      capabilities: {
        canPost: true,
        canReact: true,
        canAttach: true,
        canPin: true,
        canBroadcast: false,
        canInvite: false,
        canModerate: false,
        canManagePermissions: false,
      },
    },
    {
      id: "sp-ketoan",
      name: "ke-toan",
      topic: null,
      kind: "channel_public",
      groupId: null,
      position: 1,
      isArchived: false,
      isMember: true,
      role: "member",
      notificationLevel: "all",
      version: 1,
      createdAt: at(8, 0, 1),
    },
    {
      id: "sp-thongbao",
      name: "thong-bao-chung",
      topic: "Thông báo toàn công ty",
      kind: "channel_public",
      groupId: null,
      position: 2,
      isArchived: false,
      isMember: true,
      role: "member",
      notificationLevel: "none",
      version: 1,
      createdAt: at(8, 0, 1),
    },
  ];
  const conversations: ChatConversation[] = [
    {
      id: "dm-linh",
      kind: "direct",
      name: null,
      participants: [
        { userId: "u-ha", role: "member", joinedAt: at(8, 0, 1) },
        { userId: "u-linh", role: "member", joinedAt: at(8, 0, 1) },
      ],
      isHidden: false,
      notificationLevel: "all",
      unreadCount: 0,
      lastMessage: {
        sequence: 4,
        authorId: "u-ha",
        kind: "user",
        text: "Mình chốt 17:00 nhé",
        createdAt: at(8, 40),
      },
      lastActivityAt: at(8, 40),
      version: 1,
      createdAt: at(8, 0, 1),
    },
    {
      id: "dm-trang",
      kind: "direct",
      name: null,
      participants: [
        { userId: "u-ha", role: "member", joinedAt: at(8, 0, 1) },
        { userId: "u-trang", role: "member", joinedAt: at(8, 0, 1) },
      ],
      isHidden: false,
      notificationLevel: "all",
      unreadCount: 1,
      lastMessage: {
        sequence: 9,
        authorId: "u-trang",
        kind: "user",
        text: "Chị xem giúp em đề xuất 3 ngày đối soát",
        createdAt: at(9, 30),
      },
      lastActivityAt: at(9, 30),
      version: 1,
      createdAt: at(8, 0, 1),
    },
  ];
  const unread: ChatUnreadRow[] = [
    {
      spaceId: SPACE,
      name: "erp-q4",
      readSequence: 3,
      lastSequence: 8,
      unreadCount: 5,
      firstUnreadSequence: 4,
      mentionCount: 0,
      notificationLevel: "all",
      muted: false,
    },
    {
      spaceId: "dm-trang",
      name: "dm-trang",
      readSequence: 8,
      lastSequence: 9,
      unreadCount: 1,
      firstUnreadSequence: 9,
      mentionCount: 0,
      notificationLevel: "all",
      muted: false,
    },
    {
      spaceId: "sp-thongbao",
      name: "thong-bao-chung",
      readSequence: 0,
      lastSequence: 3,
      unreadCount: 3,
      firstUnreadSequence: 1,
      mentionCount: 0,
      notificationLevel: "none",
      muted: true,
    },
  ];
  const messages = new Map<string, ChatMessage[]>([
    [
      SPACE,
      [
        message(
          "m1",
          1,
          "u-hang",
          "Nhắc nhẹ: freeze dữ liệu hệ thống cũ lúc 17:00 chiều nay nhé cả nhà.",
          at(9, 15, 11),
        ),
        message(
          "m2",
          2,
          "u-linh",
          "Em đã đối chiếu xong 200 khách lớn nhất trên môi trường UAT.",
          at(9, 42),
          {
            threadReplyCount: 3,
            threadLastReplyAt: at(10, 12),
          },
        ),
        message(
          "m3",
          3,
          "u-linh",
          "Lệch 2 khách do trùng mã số thuế, em gửi danh sách trong thread.",
          at(9, 43),
        ),
        message(
          "m4",
          4,
          "u-quan",
          "Đã nhập xong 48.200 hồ sơ khách hàng lên UAT.",
          at(10, 5),
          {
            reactions: [
              { emoji: "👍", count: 4, reactedByMe: false },
              { emoji: "🎉", count: 2, reactedByMe: true },
            ],
          },
        ),
        message(
          "m5",
          5,
          "u-ha",
          "Cảm ơn Quân. Chiều nay mình họp với Kế toán để chốt bước gộp bản ghi.",
          at(10, 12),
          {
            reactions: [{ emoji: "❤️", count: 1, reactedByMe: false }],
          },
        ),
      ],
    ],
  ]);
  const replies = new Map<string, ChatMessage[]>([
    [
      "m2",
      [
        message(
          "r1",
          6,
          "u-linh",
          "Danh sách 2 khách lệch ở đây ạ.",
          at(9, 44),
          {
            threadRootId: "m2",
            threadSequence: 1,
            attachments: [
              {
                id: "a1",
                fileName: "khach-lech-mst.xlsx",
                sizeBytes: 48 * 1024,
                contentType: "application/vnd.ms-excel",
                uploadedBy: "u-linh",
                createdAt: at(9, 44),
                downloadPath: "/files/a1",
              },
            ],
          },
        ),
        message(
          "r2",
          7,
          "u-quan",
          "Cảm ơn Linh. Anh gộp hai bản ghi này theo mã số thuế rồi chạy lại đối chiếu.",
          at(9, 58),
          {
            threadRootId: "m2",
            threadSequence: 2,
            reactions: [{ emoji: "👍", count: 2, reactedByMe: true }],
          },
        ),
        message(
          "r3",
          8,
          "u-ha",
          "Ok, chiều nay mình họp với Kế toán để chốt.",
          at(10, 12),
          {
            threadRootId: "m2",
            threadSequence: 3,
          },
        ),
      ],
    ],
  ]);
  let activeCall: ChatCall | null = null;
  const reads: Array<{ spaceId: string; upTo: number }> = [];
  const sent: Array<{ spaceId: string; content: string; mentions?: unknown }> =
    [];
  const failures = new Map<FailKind, Failure[]>();
  let held: Promise<void> | null = null;
  let counter = 100;

  const maybeFail = (kind: FailKind) => {
    const next = failures.get(kind)?.shift();
    if (next) throw failure(next);
  };
  const all = (spaceId: string) => messages.get(spaceId) ?? [];
  const find = (id: string) => {
    for (const list of [...messages.values(), ...replies.values()]) {
      const found = list.find((m) => m.id === id);
      if (found) return found;
    }
    return undefined;
  };
  const patch = (id: string, change: Partial<ChatMessage>) => {
    for (const list of [...messages.values(), ...replies.values()]) {
      const index = list.findIndex((m) => m.id === id);
      if (index >= 0) {
        list[index] = { ...list[index]!, ...change };
        return list[index]!;
      }
    }
    throw failure("server");
  };

  async function route(
    method: string,
    url: string,
    body?: unknown,
  ): Promise<unknown> {
    await held;
    const [path, query = ""] = url.split("?");
    const params = new URLSearchParams(query);
    const [, name, ...args] = path!.split("/");
    // The workspace id is the first argument of every route.
    const [, a, b] = args as [string, string | undefined, string | undefined];
    const json = body as Record<string, unknown> | undefined;
    switch (`${method} ${name}`) {
      case "GET channels":
        return channels;
      case "GET conversations":
        return conversations;
      case "GET unread":
        return {
          spaces: unread,
          totalUnread: unread.reduce((n, r) => n + r.unreadCount, 0),
          totalMentions: 0,
        };
      case "GET channel":
        return {
          channel: channels.find((c) => c.id === a)!,
          members: PEOPLE.slice(0, 5).map((p) => ({
            userId: p.userId,
            role: "member",
            joinedAt: at(8, 0, 1),
          })),
        };
      case "GET spaceMentionables":
        return {
          people: PEOPLE.filter((p) => p.userId !== "u-ha").map((p) => ({
            userId: p.userId,
            inSpace: p.userId !== "u-trang",
          })),
          canBroadcast: false,
          broadcastConfirmAbove: 50,
          memberCount: 12,
        };
      case "GET messages": {
        const before = Number(params.get("before") ?? Infinity);
        const limit = Number(params.get("limit") ?? 50);
        const older = all(a!).filter((m) => m.sequence < before);
        const items = older.slice(-limit);
        return {
          items,
          hasOlder: older.length > items.length,
          hasNewer: false,
        };
      }
      case "POST messages": {
        maybeFail("send");
        const input = json as {
          content: string;
          clientMessageId: string;
          mentions?: unknown;
        };
        sent.push({
          spaceId: a!,
          content: input.content,
          mentions: input.mentions,
        });
        const list = all(a!);
        const next = message(
          `m${(counter += 1)}`,
          list.length + 10,
          FAKE_VIEWER.id,
          input.content,
          new Date(FAKE_NOW).toISOString(),
          {
            clientMessageId: input.clientMessageId,
          },
        );
        list.push(next);
        return next;
      }
      case "PATCH message": {
        maybeFail("edit");
        const input = json as { content: string };
        return patch(a!, {
          content: input.content,
          edited: true,
          version: (find(a!)?.version ?? 1) + 1,
        });
      }
      case "DELETE message": {
        maybeFail("delete");
        patch(a!, {
          content: null,
          deleted: true,
          deletedAt: new Date(FAKE_NOW).toISOString(),
        });
        return undefined;
      }
      case "PUT messageReaction":
      case "DELETE messageReaction": {
        maybeFail("reaction");
        const target = find(a!)!;
        const add = method === "PUT";
        const current = target.reactions ?? [];
        const existing = current.find((r) => r.emoji === b);
        const next = existing
          ? current.map((r) =>
              r.emoji === b
                ? { ...r, count: r.count + (add ? 1 : -1), reactedByMe: add }
                : r,
            )
          : add
            ? [...current, { emoji: b!, count: 1, reactedByMe: true }]
            : current;
        patch(a!, { reactions: next.filter((r) => r.count > 0) });
        return { messageId: a, reactions: next.filter((r) => r.count > 0) };
      }
      case "GET threadReplies": {
        const root = find(a!)!;
        const items = replies.get(a!) ?? [];
        return {
          root,
          thread: {
            rootMessageId: a,
            spaceId: root.spaceId,
            replyCount: items.length,
            lastReplyAt: items.at(-1)?.createdAt ?? null,
            archived: false,
            following: false,
            muted: false,
            unreadReplies: 0,
          },
          items,
          hasNewer: false,
        };
      }
      case "POST threadReplies": {
        maybeFail("reply");
        const input = json as {
          content: string;
          clientMessageId: string;
          alsoSendToChannel: boolean;
        };
        const list = replies.get(a!) ?? [];
        const next = message(
          `r${(counter += 1)}`,
          counter,
          FAKE_VIEWER.id,
          input.content,
          new Date(FAKE_NOW).toISOString(),
          {
            threadRootId: a,
            threadSequence: list.length + 1,
            clientMessageId: input.clientMessageId,
          },
        );
        list.push(next);
        replies.set(a!, list);
        return next;
      }
      case "PUT markRead": {
        maybeFail("read");
        const upTo = Number((json as { upToSequence: number }).upToSequence);
        reads.push({ spaceId: a!, upTo });
        return { spaceId: a, readSequence: upTo, lastSequence: upTo };
      }
      case "GET spacePins":
        return { items: [], nextCursor: null };
      case "PUT messagePin":
        return {
          message: find(a!),
          pinnedBy: FAKE_VIEWER.id,
          pinnedAt: new Date(FAKE_NOW).toISOString(),
        };
      case "GET spaceActiveCall":
        return activeCall;
      default:
        return undefined;
    }
  }

  const api: ChatApiClient = {
    get: (url) => route("GET", url) as never,
    post: (url, body) => route("POST", url, body) as never,
    put: (url, body) => route("PUT", url, body) as never,
    patch: (url, body) => route("PATCH", url, body) as never,
    delete: (url) => route("DELETE", url) as never,
  };

  return {
    api,
    endpoints,
    channels,
    conversations,
    unread,
    messages,
    replies,
    reads,
    sent,
    /** Fails the next write of `kind` the way the server (or the network) does. */
    failNext: (kind: FailKind, as: Failure = "server") => {
      failures.set(kind, [...(failures.get(kind) ?? []), as]);
    },
    /** Holds every read and write until the returned function runs (the skeleton state). */
    hold: () => {
      let release!: () => void;
      held = new Promise<void>((resolve) => (release = resolve));
      return () => {
        held = null;
        release();
      };
    },
    setActiveCall: (call: ChatCall | null) => {
      activeCall = call;
    },
    /** The server stores a message from someone else (and says so on the stream). */
    deliver: (spaceId: string, authorId: string, content: string) => {
      const list = all(spaceId);
      const next = message(
        `m${(counter += 1)}`,
        list.length + 10,
        authorId,
        content,
        new Date(FAKE_NOW).toISOString(),
      );
      list.push(next);
      return next;
    },
  };
}

export type FakeChat = ReturnType<typeof createFakeChat>;

/** A realtime client stand-in: tests push envelopes into the subscriptions. */
export function createFakeRealtime() {
  const listeners: Array<{
    filter: { workspaceId: string; channelId?: string; userId?: string };
    listener: (envelope: never) => void;
  }> = [];
  const states: Array<(state: string) => void> = [];
  let state = "connected";
  const typed: Array<[string, boolean | undefined]> = [];
  const ephemeral: Array<{
    channelId: string;
    listener: Parameters<ChatRealtime["subscribeEphemeral"]>[1];
  }> = [];
  const realtime: ChatRealtime = {
    subscribe: (filter, listener) => {
      const entry = { filter, listener: listener as (envelope: never) => void };
      listeners.push(entry);
      return () => {
        listeners.splice(listeners.indexOf(entry), 1);
      };
    },
    subscribeRecovery: () => () => {},
    subscribeEphemeral: (filter, listener) => {
      const entry = { channelId: filter.channelId, listener };
      ephemeral.push(entry);
      return () => {
        ephemeral.splice(ephemeral.indexOf(entry), 1);
      };
    },
    sendTyping: (channelId, stopped) => {
      typed.push([channelId, stopped]);
    },
    getState: () => state,
    subscribeState: (listener) => {
      states.push(listener);
      return () => {
        states.splice(states.indexOf(listener), 1);
      };
    },
  };
  return {
    realtime,
    typed,
    subscriptions: () => listeners.map((l) => l.filter),
    emit: (channelId: string, envelope: unknown) =>
      listeners
        .filter((l) => l.filter.channelId === channelId)
        .forEach((l) => l.listener(envelope as never)),
    /** A frame on the per-person stream. */
    emitUser: (envelope: unknown) =>
      listeners
        .filter((l) => l.filter.userId !== undefined)
        .forEach((l) => l.listener(envelope as never)),
    /** Another person starts typing in the space. */
    typing: (channelId: string, userId: string, expiresInMs = 5000) =>
      ephemeral
        .filter((e) => e.channelId === channelId)
        .forEach((e) =>
          e.listener({ kind: "typing", channelId, userId, expiresInMs }),
        ),
    /** The stream says a message of someone else was stored (`deliver` stored it on the fake server). */
    created: (spaceId: string, stored: ChatMessage) => {
      const envelope = {
        eventType: "chat.message.created",
        eventId: `evt-${stored.id}`,
        resourceId: spaceId,
        workspaceId: FAKE_WORKSPACE,
        timestamp: stored.createdAt,
        payload: {
          id: stored.id,
          sequence: stored.sequence,
          authorId: stored.authorId,
          kind: "user",
          content: stored.content,
          contentOmitted: false,
          deleted: false,
          createdAt: stored.createdAt,
          editedAt: null,
          replyToId: null,
          version: 1,
        },
      };
      listeners
        .filter((l) => l.filter.channelId === spaceId)
        .forEach((l) => l.listener(envelope as never));
    },
    setState: (next: string) => {
      state = next;
      states.forEach((l) => l(next));
    },
  };
}
