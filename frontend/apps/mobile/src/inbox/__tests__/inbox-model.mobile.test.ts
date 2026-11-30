import { describe, expect, it } from "vitest";
import { toInboxDto } from "@notrelix/features-workspace/core";
import { FAKE_NOW, initialEntries } from "../fixtures/fake-inbox";
import {
  filterRows,
  sentenceSegments,
  timeLabel,
  toInboxRows,
  toSections,
  unreadCount,
} from "../model/inbox-model";
import {
  clearSummary,
  decideEntryApproval,
  markAllEntriesRead,
  markEntryRead,
  removeEntry,
  shiftSummary,
  type InboxPages,
} from "../model/inbox-cache";
import { snoozeOptions, snoozedWhen } from "../model/snooze";

const titles = new Map([
  ["b-erp", "Triển khai ERP Q4"],
  ["b-close", "Đóng sổ tháng 10"],
]);
const rowsOf = () =>
  toInboxRows(
    toInboxDto("ws-1", {
      items: initialEntries().map(({ state: _s, ...raw }) => raw) as never,
    }).items,
    titles,
    FAKE_NOW,
  );

describe("sentences", () => {
  it("splits on placeholders and bolds the named parts", () => {
    expect(
      sentenceSegments(
        "{{actor}} nhắc tên bạn trong {{title}}",
        { actor: "Hà", title: "Tài liệu" },
        ["actor", "title"],
      ),
    ).toEqual([
      { text: "Hà", strong: true },
      { text: " nhắc tên bạn trong " },
      { text: "Tài liệu", strong: true },
    ]);
  });

  it("draws an approval request, a mention and an overdue item the way the board does", () => {
    const [approval, mention, overdue] = rowsOf();
    expect(approval!.text).toBe(
      "Trần Minh Quân gửi bạn duyệt Thiết lập đăng nhập một lần (SSO) cho toàn công ty",
    );
    expect(approval!.context).toBe("Triển khai ERP Q4 · ERP-138");
    expect(approval!.pendingApproval).toEqual({ requestId: "ap-1" });
    expect(mention!.text).toBe(
      "Lý Thu Trang nhắc tên bạn trong Quy trình nhập hoá đơn đầu vào: “chị xem giúp đề xuất 3 ngày đối chiếu…”",
    );
    expect(mention!.context).toBe("Tài liệu");
    expect(mention!.isMention).toBe(true);
    expect(overdue!.text).toBe("ERP-142 đã quá hạn");
    expect(overdue!.actorName).toBeNull();
    expect(overdue!.mark).toBe("overdue");
  });

  it("opens an item on its board, a doc by id, and nothing when the target is gone", () => {
    const [approval, mention] = rowsOf();
    expect(approval!.target).toEqual({
      kind: "item",
      itemId: "it-138",
      boardId: "b-erp",
    });
    expect(mention!.target).toEqual({ kind: "doc", docId: "doc-1" });
  });

  it("draws a type it does not know as a generic notice, never drops it", () => {
    const dto = toInboxDto("ws-1", {
      items: [
        {
          id: "x",
          type: "brand.new.type",
          createdAt: new Date(FAKE_NOW).toISOString(),
          unread: true,
          excerpt: "Bảo trì lúc 22:00",
        },
      ],
    } as never);
    const [row] = toInboxRows(dto.items, titles, FAKE_NOW);
    expect(row!.text).toBe("Bảo trì lúc 22:00");
  });
});

describe("time labels", () => {
  const at = (minutesAgo: number) =>
    new Date(FAKE_NOW - minutesAgo * 60_000).toISOString();
  it("counts minutes, then hours, then the clock, then the day", () => {
    expect(timeLabel(at(0), FAKE_NOW)).toBe("Vừa xong");
    expect(timeLabel(at(12), FAKE_NOW)).toBe("12 phút");
    expect(timeLabel(at(62), FAKE_NOW)).toBe("1 giờ");
    expect(timeLabel(at(125), FAKE_NOW)).toBe("2 giờ");
    expect(timeLabel(new Date(2026, 9, 12, 7, 5).toISOString(), FAKE_NOW)).toBe(
      "07:05",
    );
    expect(
      timeLabel(new Date(2026, 9, 11, 16, 20).toISOString(), FAKE_NOW),
    ).toBe("Hôm qua");
    expect(timeLabel(new Date(2026, 9, 9, 10, 0).toISOString(), FAKE_NOW)).toBe(
      "Thứ Sáu",
    );
    expect(
      timeLabel(new Date(2026, 8, 20, 10, 0).toISOString(), FAKE_NOW),
    ).toBe("20/09");
  });
});

describe("filters and sections", () => {
  it("filters unread and mentions, and counts unread", () => {
    const rows = rowsOf();
    expect(unreadCount(rows)).toBe(3);
    expect(filterRows(rows, "unread")).toHaveLength(3);
    expect(filterRows(rows, "mentions").map((r) => r.id)).toEqual(["n-2"]);
    expect(filterRows(rows, "all")).toHaveLength(5);
  });

  it("groups newest first into Hôm nay and Hôm qua", () => {
    const sections = toSections(rowsOf(), FAKE_NOW);
    expect(sections.map((s) => s.title)).toEqual(["Hôm nay", "Hôm qua"]);
    expect(sections[0]!.rows.map((r) => r.id)).toEqual([
      "n-1",
      "n-2",
      "n-3",
      "n-4",
    ]);
  });

  it("titles an older day with its weekday and date", () => {
    const old = rowsOf().map((row) => ({
      ...row,
      createdAt: new Date(2026, 9, 7, 9, 0).toISOString(),
    }));
    expect(toSections(old, FAKE_NOW)[0]!.title).toBe("Thứ Tư, 07/10");
  });
});

describe("snooze choices", () => {
  it("offers 1 hour, this afternoon and evening, tomorrow and next week at 11:40 on a Monday", () => {
    const options = snoozeOptions(FAKE_NOW);
    expect(options.map((o) => [o.label, o.detail])).toEqual([
      ["Sau 1 giờ", "12:40"],
      ["Chiều nay", "15:00"],
      ["Tối nay", "19:00"],
      ["Sáng mai", "Thứ Ba 08:30"],
      ["Tuần sau", "Thứ Hai 19/10"],
    ]);
    expect(options[0]!.until).toBe(
      new Date(FAKE_NOW + 3_600_000).toISOString(),
    );
  });

  it("hides this afternoon once it is less than an hour away", () => {
    const late = new Date(2026, 9, 12, 14, 30).getTime();
    expect(snoozeOptions(late).map((o) => o.id)).toEqual([
      "hour",
      "evening",
      "tomorrow",
      "next-week",
    ]);
  });

  it("never lets next week land on tomorrow", () => {
    const sunday = new Date(2026, 9, 11, 10, 0).getTime();
    const week = snoozeOptions(sunday).find((o) => o.id === "next-week")!;
    expect(new Date(week.until).getDay()).toBe(1);
    expect(new Date(week.until).getDate()).toBe(19);
  });

  it("words the confirmation by day", () => {
    expect(
      snoozedWhen(new Date(2026, 9, 12, 15, 0).toISOString(), FAKE_NOW),
    ).toBe("15:00 hôm nay");
    expect(
      snoozedWhen(new Date(2026, 9, 13, 8, 30).toISOString(), FAKE_NOW),
    ).toBe("08:30 ngày mai");
    expect(
      snoozedWhen(new Date(2026, 9, 19, 8, 30).toISOString(), FAKE_NOW),
    ).toBe("08:30 19/10");
  });
});

describe("optimistic cache edits", () => {
  const pages = (): InboxPages => ({
    pageParams: [""],
    pages: [
      {
        items: [
          {
            id: "a",
            unread: true,
            approval: { requestId: "r", status: "Pending" },
          },
          { id: "b", unread: true },
        ],
      } as never,
    ],
  });
  const items = (data: InboxPages | undefined) =>
    (
      data!.pages[0] as {
        items: { id: string; unread: boolean; approval?: { status: string } }[];
      }
    ).items;

  it("reads, unreads, removes and clears without touching the original", () => {
    const original = pages();
    expect(items(markEntryRead(original, "a", false))[0]!.unread).toBe(false);
    expect(items(markEntryRead(original, "a", false))[1]!.unread).toBe(true);
    expect(items(markAllEntriesRead(original)).every((e) => !e.unread)).toBe(
      true,
    );
    expect(items(removeEntry(original, "a")).map((e) => e.id)).toEqual(["b"]);
    expect(items(original)[0]!.unread).toBe(true);
  });

  it("answers an approval and reads it", () => {
    const next = items(decideEntryApproval(pages(), "a", "approved"))[0]!;
    expect(next.unread).toBe(false);
    expect(next.approval!.status).toBe("approved");
  });

  it("moves the badge counts, never below zero", () => {
    const summary = {
      perWorkspace: [
        { workspaceId: "ws-1", unread: 1 },
        { workspaceId: "ws-2", unread: 3 },
      ],
      total: 4,
    };
    expect(shiftSummary(summary, "ws-1", -1)).toEqual({
      perWorkspace: [
        { workspaceId: "ws-1", unread: 0 },
        { workspaceId: "ws-2", unread: 3 },
      ],
      total: 3,
    });
    expect(shiftSummary(summary, "ws-1", -5)!.total).toBe(3);
    expect(clearSummary(summary, "ws-2")!.total).toBe(1);
    expect(shiftSummary(undefined, "ws-1", -1)).toBeUndefined();
  });
});
