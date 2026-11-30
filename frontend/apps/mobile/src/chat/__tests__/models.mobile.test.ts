import { describe, expect, it } from "vitest";
import type { ChatMessage, PendingMessage } from "@notrelix/features-chat/core";
import {
  buildChatList,
  conversationPreview,
  unreadConversationCount,
} from "../model/list-model";
import { agoText, dayLabel, listTimeLabel } from "../model/time";
import {
  AT_END_THRESHOLD,
  countNewFromOthers,
  distanceFromEnd,
  hasActions,
  messageActionsFor,
  pendingStatus,
  reactionChange,
} from "../model/timeline-model";
import {
  EMPTY_DRAFT,
  mentionSuggestions,
  mentionTrigger,
  pickMention,
  prepareSend,
} from "../model/composer-model";
import { pendingReply } from "../model/thread-model";
import { uuidV4, ensureRandomUuid } from "../host/random-uuid";
import { PEOPLE, FAKE_NOW, createFakeChat } from "../fixtures/fake-chat";

const NOW = FAKE_NOW;
const iso = (d: number, h: number, m: number) =>
  new Date(2026, 9, d, h, m).toISOString();

const msg = (over: Partial<ChatMessage> = {}): ChatMessage => ({
  id: "m",
  spaceId: "s",
  sequence: 1,
  kind: "user",
  authorId: "u-quan",
  content: "xin chào",
  clientMessageId: null,
  replyToId: null,
  edited: false,
  deleted: false,
  createdAt: iso(12, 9, 0),
  editedAt: null,
  deletedAt: null,
  version: 1,
  ...over,
});

describe("list time labels", () => {
  it("counts minutes inside the hour, hours inside six, then the clock", () => {
    expect(listTimeLabel(iso(12, 10, 18), NOW)).toBe("12 phút");
    expect(listTimeLabel(iso(12, 10, 29), NOW)).toBe("1 phút");
    expect(listTimeLabel(iso(12, 9, 30), NOW)).toBe("1 giờ");
    expect(listTimeLabel(iso(12, 0, 5), NOW)).toBe("00:05");
  });
  it("says Hôm qua, then the weekday inside a week, then the date", () => {
    expect(listTimeLabel(iso(11, 20, 0), NOW)).toBe("Hôm qua");
    expect(listTimeLabel(iso(9, 20, 0), NOW)).toBe("Thứ Sáu");
    expect(listTimeLabel(iso(1, 20, 0), NOW)).toBe("01/10");
  });
  it("labels days and the age of a thread", () => {
    expect(dayLabel("2026-10-12", NOW)).toBe("Hôm nay");
    expect(dayLabel("2026-10-11", NOW)).toBe("Hôm qua");
    expect(dayLabel("2026-10-05", NOW)).toBe("Thứ Hai, 05/10");
    expect(dayLabel("2025-12-24", NOW)).toBe("Thứ Tư, 24/12/2025");
    expect(agoText(iso(12, 9, 30), NOW)).toBe("1 giờ trước");
    expect(agoText(iso(10, 9, 30), NOW)).toBe("2 ngày trước");
  });
});

describe("chat list model", () => {
  const nameOf = (id: string) =>
    PEOPLE.find((p) => p.userId === id)?.name ?? "?";
  const fake = createFakeChat();
  const input = {
    channels: fake.channels,
    conversations: fake.conversations,
    unread: { spaces: fake.unread, totalUnread: 8, totalMentions: 0 },
    viewerId: "u-ha",
    nameOf,
    now: NOW,
  };
  it("splits unread (not muted), channels and direct messages", () => {
    const sections = buildChatList(input);
    expect(sections.unread.map((r) => r.id)).toEqual(["dm-trang", "sp-erp"]);
    expect(sections.channels.map((r) => r.name)).toEqual([
      "ke-toan",
      "thong-bao-chung",
    ]);
    expect(sections.direct.map((r) => r.name)).toEqual(["Đỗ Khánh Linh"]);
  });
  it("hides archived channels, channels the person is not in, and hidden conversations", () => {
    const sections = buildChatList({
      ...input,
      channels: [
        { ...fake.channels[0]!, isArchived: true },
        { ...fake.channels[1]!, isMember: false },
        fake.channels[2]!,
      ],
      conversations: [{ ...fake.conversations[0]!, isHidden: true }],
    });
    expect(
      [...sections.unread, ...sections.channels, ...sections.direct].map(
        (r) => r.name,
      ),
    ).toEqual(["thong-bao-chung"]);
  });
  it("puts a row with a mention before others in the unread section", () => {
    const sections = buildChatList({
      ...input,
      unread: {
        spaces: fake.unread.map((r) =>
          r.spaceId === "sp-erp" ? { ...r, mentionCount: 1 } : r,
        ),
        totalUnread: 8,
        totalMentions: 1,
      },
    });
    expect(sections.unread[0]!.id).toBe("sp-erp");
  });
  it("names a group by its people and previews with the author", () => {
    const group = {
      ...fake.conversations[0]!,
      kind: "group" as const,
      participants: [
        { userId: "u-ha", role: "member" as const, joinedAt: "" },
        { userId: "u-linh", role: "member" as const, joinedAt: "" },
        { userId: "u-quan", role: "member" as const, joinedAt: "" },
      ],
      lastMessage: {
        sequence: 1,
        authorId: "u-quan",
        kind: "user" as const,
        text: "ok",
        createdAt: iso(12, 9, 0),
      },
    };
    const row = buildChatList({ ...input, conversations: [group] }).direct[0]!;
    expect(row.name).toBe("Đỗ Khánh Linh, Trần Minh Quân");
    expect(row.subtitle).toBe("Trần Minh Quân: ok");
    expect(
      conversationPreview(
        { ...group, lastMessage: { ...group.lastMessage, text: null } },
        "u-ha",
        nameOf,
      ),
    ).toBe("Tin nhắn đã bị xoá");
  });
  it("counts unread conversations for the tab badge, muted ones left out", () => {
    expect(
      unreadConversationCount({
        channels: fake.channels,
        conversations: fake.conversations,
        unread: input.unread,
      }),
    ).toBe(2);
    expect(
      unreadConversationCount({
        channels: undefined,
        conversations: undefined,
        unread: undefined,
      }),
    ).toBe(0);
  });
});

describe("timeline model", () => {
  it("measures the distance to the end and the new messages from others", () => {
    expect(
      distanceFromEnd({
        contentOffset: { y: 3400 },
        contentSize: { height: 4000 },
        layoutMeasurement: { height: 600 },
      }),
    ).toBe(0);
    expect(
      distanceFromEnd({
        contentOffset: { y: 0 },
        contentSize: { height: 4000 },
        layoutMeasurement: { height: 600 },
      }),
    ).toBeGreaterThan(AT_END_THRESHOLD);
    const list = [
      msg({ sequence: 3 }),
      msg({ sequence: 4, authorId: "u-ha" }),
      msg({ sequence: 5, deleted: true }),
      msg({ sequence: 6 }),
    ];
    expect(countNewFromOthers(list, 2, "u-ha")).toBe(2);
  });
  it("offers the actions the server grants, and edit/delete on own live messages only", () => {
    const ctx = {
      viewerId: "u-ha",
      archived: false,
      capabilities: undefined,
      allowReply: true,
      pinned: false,
    };
    const own = messageActionsFor(msg({ authorId: "u-ha" }), ctx);
    expect(own).toMatchObject({
      react: true,
      reply: true,
      copy: true,
      pin: true,
      edit: true,
      remove: true,
    });
    expect(messageActionsFor(msg(), ctx)).toMatchObject({
      edit: false,
      remove: false,
    });
    expect(
      messageActionsFor(msg({ authorId: "u-ha" }), { ...ctx, pinned: true }),
    ).toMatchObject({ pin: false, unpin: true });
    expect(hasActions(messageActionsFor(msg({ deleted: true }), ctx))).toBe(
      false,
    );
    expect(hasActions(messageActionsFor(msg({ kind: "system" }), ctx))).toBe(
      false,
    );
    expect(messageActionsFor(msg(), { ...ctx, allowReply: false }).reply).toBe(
      false,
    );
    const archived = messageActionsFor(msg({ authorId: "u-ha" }), {
      ...ctx,
      archived: true,
    });
    expect(archived).toMatchObject({
      react: false,
      edit: false,
      remove: false,
    });
    const readOnly = messageActionsFor(msg(), {
      ...ctx,
      capabilities: {
        canPost: false,
        canReact: false,
        canAttach: false,
        canPin: false,
        canBroadcast: false,
        canInvite: false,
        canModerate: false,
        canManagePermissions: false,
      },
    });
    expect(readOnly).toMatchObject({ react: false, reply: false, pin: false });
  });
  it("toggles a reaction on or off by what the viewer already did", () => {
    const base = msg({
      reactions: [{ emoji: "👍", count: 2, reactedByMe: true }],
    });
    expect(reactionChange(base, "👍")).toEqual({
      messageId: "m",
      kind: "👍",
      add: false,
    });
    expect(reactionChange(base, "❤️")).toEqual({
      messageId: "m",
      kind: "❤️",
      add: true,
    });
  });
  it("describes a pending send and a failed one", () => {
    const pending: PendingMessage = {
      clientMessageId: "c",
      spaceId: "s",
      content: "x",
      authorId: "u-ha",
      createdAt: iso(12, 9, 0),
      status: "sending",
      failure: null,
    };
    expect(pendingStatus(pending)).toMatchObject({
      sending: true,
      failed: false,
    });
    expect(
      pendingStatus({ ...pending, status: "failed", failure: "retryable" }),
    ).toMatchObject({ failed: true, retryable: true, note: "Không gửi được" });
    expect(
      pendingStatus({ ...pending, status: "failed", failure: "refused" }),
    ).toMatchObject({ retryable: false });
    expect(
      pendingStatus({
        ...pending,
        status: "failed",
        failure: "retryable",
        limit: "rate-limited",
      }).note,
    ).toBe("Gửi quá nhanh, thử lại sau");
    expect(pendingReply("pending", "a")).toEqual({
      content: "a",
      failed: false,
    });
    expect(pendingReply("error", "a")).toEqual({ content: "a", failed: true });
    expect(pendingReply("idle", undefined)).toBeNull();
    expect(pendingReply("success", "a")).toBeNull();
  });
});

describe("composer model", () => {
  const people = new Map(PEOPLE.map((p) => [p.userId, p]));
  const mentionables = {
    people: [
      { userId: "u-linh", inSpace: true },
      { userId: "u-trang", inSpace: false },
      { userId: "u-ha", inSpace: true },
    ],
    canBroadcast: false,
    broadcastConfirmAbove: 50,
    memberCount: 3,
  };
  it("finds the @ the caret is in, and ignores #", () => {
    expect(mentionTrigger("Anh @Lin", 8)).toMatchObject({
      trigger: "@",
      query: "Lin",
    });
    expect(mentionTrigger("Anh@Lin", 7)).toBeNull();
    expect(mentionTrigger("xem #kênh", 9)).toBeNull();
  });
  it("lists channel members first, never the viewer, and filters without accents", () => {
    const all = mentionSuggestions(
      mentionTrigger("@", 1),
      mentionables,
      people,
      "u-ha",
    );
    expect(all.map((s) => s.person.userId)).toEqual(["u-linh", "u-trang"]);
    expect(
      mentionSuggestions(
        mentionTrigger("@khanh", 6),
        mentionables,
        people,
        "u-ha",
      ).map((s) => s.person.userId),
    ).toEqual(["u-linh"]);
    expect(mentionSuggestions(null, mentionables, people, "u-ha")).toEqual([]);
  });
  it("inserts the picked person and sends the mention with its position", () => {
    const trigger = mentionTrigger("Anh @Lin", 8)!;
    const picked = pickMention(
      { text: "Anh @Lin", tracked: [] },
      trigger,
      8,
      PEOPLE[1]!,
    );
    expect(picked.draft.text).toBe("Anh @Đỗ Khánh Linh ");
    const send = prepareSend(picked.draft);
    expect(send).toMatchObject({ ok: true, content: "Anh @Đỗ Khánh Linh" });
    expect(send.ok && send.mentions).toEqual([
      { kind: "user", start: 4, length: 14, userId: "u-linh" },
    ]);
  });
  it("refuses empty and too long text", () => {
    expect(prepareSend(EMPTY_DRAFT)).toEqual({ ok: false, reason: "empty" });
    expect(prepareSend({ text: "x".repeat(4001), tracked: [] })).toEqual({
      ok: false,
      reason: "too-long",
    });
  });
});

describe("ids", () => {
  it("makes version 4 ids and fills crypto.randomUUID when the runtime has none", () => {
    expect(uuidV4()).toMatch(
      /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/,
    );
    const root = globalThis as { crypto?: { randomUUID?: () => string } };
    const saved = root.crypto?.randomUUID;
    try {
      if (root.crypto) root.crypto.randomUUID = undefined;
      ensureRandomUuid();
      expect(typeof root.crypto?.randomUUID).toBe("function");
      expect(root.crypto!.randomUUID!()).toMatch(/-4/);
    } finally {
      if (root.crypto) root.crypto.randomUUID = saved;
    }
  });
});
