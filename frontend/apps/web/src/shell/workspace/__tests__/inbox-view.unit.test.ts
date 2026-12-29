import { describe, expect, it } from "vitest";
import { workspaceInboxCopy } from "@notrelix/features-workspace/web";
import { snoozeUntil, toInboxEntries } from "../inbox-view";
import { toInboxDto } from "../work-feed-bridge";
import type { InboxEntryDto } from "../work-feed-bridge";

const NOW = Date.parse("2026-10-12T10:40:00+07:00");
const copy = workspaceInboxCopy("vi");
const deps = {
  copy,
  now: NOW,
  departments: new Map(),
  hrefFor: () => null,
  weekday: () => "thứ Tư",
};

const base: InboxEntryDto = {
  id: "n1",
  createdAt: "2026-10-12T03:28:00.000Z",
  unread: true,
  type: "approval_requested",
  actor: { id: "u1", name: "Trần Minh Quân" },
  need: "approve",
  approval: null,
  following: false,
  muted: false,
  done: false,
  snoozedUntil: null,
  target: {
    kind: "item",
    id: "i1",
    key: "ERP-138",
    title: "Thiết lập SSO",
    boardId: "b1",
    boardName: "Triển khai ERP Q4",
    departmentId: null,
    owner: null,
  },
  excerpt: null,
  dueAt: null,
  permission: null,
  bundle: null,
  detail: {
    approval: {
      soleApprover: true,
      summary: "cấu hình đăng nhập một lần",
      changes: [],
    },
    item: {
      status: { optionId: "s", label: "Chờ duyệt", bucket: "review" },
      priority: "high",
      dueAt: "2026-10-14T10:00:00.000Z",
      commentCount: 4,
    },
    latestComment: null,
  },
};

describe("toInboxEntries", () => {
  it("builds the approval row and its reading pane in Vietnamese", () => {
    const [item] = toInboxEntries([base], deps);
    expect(item?.segments.map((s) => s.text).join("")).toBe(
      "Trần Minh Quân gửi bạn duyệt Thiết lập SSO",
    );
    expect(item?.context?.label).toBe("Triển khai ERP Q4 · ERP-138");
    expect(item?.need).toBe("approve");
    expect(item?.detail?.event.when).toBe(
      "Hôm nay 10:28 · bạn là người duyệt duy nhất · cần duyệt trước thứ Tư 14/10",
    );
    expect(item?.detail?.card?.priority).toBe("Cao");
    expect(item?.detail?.card?.approvable).toBe(true);
  });

  it("counts the days an overdue item is late", () => {
    const [item] = toInboxEntries(
      [
        {
          ...base,
          type: "overdue",
          need: "overdue",
          actor: null,
          dueAt: "2026-10-10T10:00:00.000Z",
          detail: null,
        },
      ],
      deps,
    );
    expect(item?.segments.map((s) => s.text).join("")).toContain(
      "đã quá hạn 2 ngày",
    );
  });
});

describe("unknown and automation notifications", () => {
  it("draws a type the page does not know as a generic system row with its own text", () => {
    const dto = toInboxDto("w1", {
      items: [
        {
          id: "n9",
          type: "billing.something-new",
          createdAt: "2026-10-12T03:28:00.000Z",
          unread: true,
          excerpt: "Your plan changed",
        },
      ],
    } as never);
    expect(dto.items).toHaveLength(1);
    expect(dto.items[0]?.type).toBe("system");
    const [row] = toInboxEntries(dto.items, deps);
    expect(row?.kind).toBe("system");
    expect(row?.segments.map((s) => s.text).join("")).toBe("Your plan changed");
  });

  it("draws a nudge, a due reminder and a new form response (UC-WM-R07, D78.2)", () => {
    const dto = toInboxDto("w1", {
      items: [
        {
          id: "n10",
          type: "work.item.reminder",
          createdAt: "2026-10-12T03:28:00.000Z",
          unread: true,
          actor: { id: "u2", name: "Lê An" },
          target: { kind: "item", id: "i1", title: "Thiết lập SSO" },
        },
        {
          id: "n11",
          type: "work.item.due-reminder",
          createdAt: "2026-10-12T03:28:00.000Z",
          unread: true,
          target: { kind: "item", id: "i1", title: "Thiết lập SSO" },
        },
        {
          id: "n12",
          type: "work.form.submission-created",
          createdAt: "2026-10-12T03:28:00.000Z",
          unread: true,
          excerpt: "Đăng ký tuyển dụng",
          target: {
            kind: "board",
            id: "b9",
            boardId: "b9",
            title: "Tuyển dụng",
          },
        },
      ],
    } as never);
    expect(dto.items.map((item) => item.type)).toEqual([
      "nudge",
      "due_reminder",
      "form_response",
    ]);
    expect(dto.items[2]?.target).toMatchObject({
      kind: "board",
      boardId: "b9",
    });
    const text = toInboxEntries(dto.items, deps).map((row) =>
      row.segments.map((s) => s.text).join(""),
    );
    expect(text).toEqual([
      "Lê An hỏi bạn tiến độ của Thiết lập SSO",
      "Thiết lập SSO sắp đến hạn",
      "Có phản hồi mới cho Đăng ký tuyển dụng trong Tuyển dụng",
    ]);
  });

  it("draws an automation message about an item", () => {
    const dto = toInboxDto("w1", {
      items: [
        {
          id: "n8",
          type: "work.item.automation",
          createdAt: "2026-10-12T03:28:00.000Z",
          unread: true,
          excerpt: "Please check",
          target: { kind: "item", id: "i1", title: "Thiết lập SSO" },
        },
      ],
    } as never);
    expect(dto.items[0]?.type).toBe("automation");
    const [row] = toInboxEntries(dto.items, deps);
    expect(row?.segments.map((s) => s.text).join("")).toContain(
      "Thiết lập SSO",
    );
  });

  it("draws a reply to a thread and a comment on a followed page (UC-COL-D11, D12)", () => {
    const dto = toInboxDto("w1", {
      items: [
        {
          id: "n9",
          type: "collaboration.comment.replied",
          createdAt: "2026-10-12T03:28:00.000Z",
          unread: true,
          actor: { userId: "u1", name: "Trần Minh Quân" },
          excerpt: "Đồng ý",
          target: { kind: "doc", id: "p1", title: "Kế hoạch Q4" },
        },
        {
          id: "n10",
          type: "documents.page.commented",
          createdAt: "2026-10-12T03:29:00.000Z",
          unread: true,
          actor: { userId: "u1", name: "Trần Minh Quân" },
          excerpt: "Xem lại mục 2",
          target: { kind: "doc", id: "p1", title: "Kế hoạch Q4" },
        },
      ],
    } as never);
    expect(dto.items.map((entry) => entry.type)).toEqual([
      "comment_reply",
      "followed_comment",
    ]);
    const [reply, pageComment] = toInboxEntries(dto.items, deps).map((row) =>
      row.segments.map((part) => part.text).join(""),
    );
    expect(reply).toContain("trả lời trong thảo luận bạn tham gia ở");
    expect(reply).toContain("Kế hoạch Q4");
    expect(reply).toContain("Đồng ý");
    expect(pageComment).toContain("bình luận trong Kế hoạch Q4");
  });

  it("marks a mention that needs a reply, a muted thread and a done entry", () => {
    const dto = toInboxDto(
      "w1",
      {
        items: [
          {
            id: "n7",
            type: "mention.created",
            createdAt: "2026-10-12T03:28:00.000Z",
            unread: false,
            needsReply: true,
            muted: true,
            excerpt: "ping",
          },
        ],
      } as never,
      "done",
    );
    const entry = dto.items[0];
    expect(entry?.need).toBe("reply");
    expect(entry?.muted).toBe(true);
    expect(entry?.done).toBe(true);
    expect(dto.counts.need).toBe(1);
  });
});

describe("approval notifications", () => {
  const requested = (status: string) =>
    toInboxDto("w1", {
      items: [
        {
          id: "n6",
          type: "approval.requested",
          createdAt: "2026-10-12T03:28:00.000Z",
          unread: true,
          actor: { id: "u1", name: "Quân" },
          excerpt: "Please look",
          target: { kind: "item", id: "i1", title: "Thiết lập SSO" },
          approval: { requestId: "r1", status },
        },
      ],
    } as never);

  it("lets the named approver decide while the request is pending", () => {
    const dto = requested("Pending");
    expect(dto.items[0]?.type).toBe("approval_requested");
    expect(dto.items[0]?.need).toBe("approve");
    expect(dto.items[0]?.approval).toEqual({
      requestId: "r1",
      status: "pending",
    });
    const [row] = toInboxEntries(dto.items, deps);
    expect(row?.detail?.card?.approvable).toBe(true);
  });

  it("offers no decision once the request was decided", () => {
    const dto = requested("Approved");
    expect(dto.items[0]?.need).toBeNull();
    const [row] = toInboxEntries(dto.items, deps);
    expect(row?.detail?.card?.approvable).toBe(false);
  });

  it("tells the requester about the decision with the approver's words", () => {
    const dto = toInboxDto("w1", {
      items: [
        {
          id: "n5",
          type: "approval.rejected",
          createdAt: "2026-10-12T03:28:00.000Z",
          unread: true,
          actor: { id: "u2", name: "Lan" },
          excerpt: "Needs a budget",
          target: { kind: "item", id: "i1", title: "Thiết lập SSO" },
        },
      ],
    } as never);
    expect(dto.items[0]?.type).toBe("approval_rejected");
    const [row] = toInboxEntries(dto.items, deps);
    expect(row?.segments.map((s) => s.text).join("")).toBe(
      "Lan yêu cầu sửa Thiết lập SSO: “Needs a budget”",
    );
  });
});

describe("chat message notifications (UC-CHT-G09)", () => {
  const chat = (type: string, title: string, excerpt: string | null) =>
    toInboxDto("ws-1", {
      items: [
        {
          id: "c1",
          type,
          createdAt: "2026-10-12T03:28:00.000Z",
          unread: true,
          actor: { id: "u2", name: "Lan" },
          excerpt,
          target: { kind: "chat", id: "space-1", title },
        },
      ],
    } as never);
  const text = (dto: ReturnType<typeof chat>) =>
    toInboxEntries(dto.items, deps)[0]
      ?.segments.map((s) => s.text)
      .join("");

  it("draws a message a moderator removed with the channel and no text (UC-CHT-H03)", () => {
    const removed = chat("chat.message-removed", "general", null);
    expect(removed.items[0]?.type).toBe("chat_removed");
    expect(text(removed)).toBe(
      "Người kiểm duyệt (Lan) đã gỡ tin nhắn của bạn trong general",
    );
  });

  it("draws a mention, a direct message, a thread reply and a broadcast with the channel and a short preview", () => {
    const mention = chat("chat.mention", "general", "xin chào");
    expect(mention.items[0]?.type).toBe("chat_mention");
    expect(mention.items[0]?.target.kind).toBe("chat");
    expect(mention.counts.mention).toBe(1);
    expect(text(mention)).toBe("Lan nhắc tên bạn trong general: “xin chào”");
    expect(text(chat("chat.direct-message", "general", "hi"))).toContain(
      "Lan nhắn cho bạn trong general",
    );
    expect(text(chat("chat.thread-reply", "general", "ok"))).toContain(
      "chuỗi bạn theo dõi",
    );
    expect(text(chat("chat.broadcast", "general", "all"))).toContain(
      "gửi cho mọi người trong general",
    );
  });

  it("names a conversation without a name by the word for one", () => {
    expect(text(chat("chat.direct-message", "", "hi"))).toBe(
      `Lan nhắn cho bạn trong ${copy.feed.chatConversation}: “hi”`,
    );
  });

  it("opens a chat notification through the host link of its target", () => {
    const [row] = toInboxEntries(chat("chat.mention", "general", "a").items, {
      ...deps,
      hrefFor: (target) => (target.kind === "chat" ? "/chat" : null),
    });
    expect(row?.detail?.openHref).toBe("/chat");
  });
});

describe("snoozed row time", () => {
  it("says when a snoozed row returns: tomorrow, today or a date", () => {
    const when = (until: string | null) =>
      toInboxEntries([{ ...base, snoozed: true, snoozedUntil: until }], deps)[0]
        ?.snoozedWhen;
    expect(when("2026-10-13T01:00:00.000Z")).toBe("08:00 ngày mai");
    expect(when("2026-10-12T05:00:00.000Z")).toBe("12:00 hôm nay");
    expect(when("2026-10-19T01:00:00.000Z")).toContain("08:00");
    expect(when(null)).toBeNull();
  });
});

describe("snoozeUntil", () => {
  const monday = new Date(2026, 9, 12, 14, 0, 0).getTime();
  it("is an hour, the next morning or the next Monday morning", () => {
    expect(Date.parse(snoozeUntil("hour", monday)) - monday).toBe(3_600_000);
    const tomorrow = new Date(snoozeUntil("tomorrow", monday));
    expect([tomorrow.getDate(), tomorrow.getHours()]).toEqual([13, 8]);
    const week = new Date(snoozeUntil("next-week", monday));
    expect([week.getDate(), week.getDay(), week.getHours()]).toEqual([
      19, 1, 8,
    ]);
  });
});

describe("a connection that needs authorizing again (UC-INT-I04)", () => {
  it("draws the connection as the target, names it and carries no other text", () => {
    const dto = toInboxDto("ws-1", {
      items: [
        {
          id: "k1",
          type: "integrations.connection.expired",
          createdAt: "2026-12-13T03:28:00.000Z",
          unread: true,
          excerpt: "Slack (Minh An)",
          target: {
            kind: "connection",
            id: "conn-1",
            title: "Slack (Minh An)",
          },
        },
      ],
    } as never);

    expect(dto.items[0]?.type).toBe("connection_expired");
    expect(dto.items[0]?.target).toMatchObject({
      kind: "connection",
      id: "conn-1",
    });
    expect(
      toInboxEntries(dto.items, deps)[0]
        ?.segments.map((s) => s.text)
        .join(""),
    ).toBe("Slack (Minh An) cần được uỷ quyền lại");
  });
});
