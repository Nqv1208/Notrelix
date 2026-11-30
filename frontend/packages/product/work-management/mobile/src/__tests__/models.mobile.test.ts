import { describe, expect, it } from "vitest";
import { FAKE_NOW, createFakeWork } from "../fixtures";
import { dueLabel, postponedDueAt } from "../model/due";
import {
  dueFromDay,
  monthGrid,
  presetDay,
  sameDay,
  timeOf,
} from "../model/calendar";
import { agoText, dateLine, givenName, greetingFor } from "../model/format";
import {
  filterCounts,
  matchesFilter,
  toSections,
  toWorkRow,
  toWorkRows,
} from "../model/my-work-model";
import { rowActionSet } from "../model/row-actions";
import {
  applyRowOp,
  isConflict,
  ledgerReducer,
  writeCaption,
} from "../model/row-writes";
import { toMyWorkExtended } from "@notrelix/work-management-state";
import { buildSpaceRows } from "../model/spaces-model";
import {
  activeMention,
  insertMention,
  mentionSuggestions,
  mentionedIn,
  splitMentions,
} from "../model/mentions";
import {
  itemScreenState,
  plainDescription,
  propertyValues,
  toItemView,
} from "../model/item-model";
import { activitySentence, fileCaption, threadTime } from "../model/thread";

const feedOf = async () => {
  const fake = createFakeWork();
  const raw = await fake.client.api.get<never>(
    "/workspaces/ws-1/my-work/extended",
  );
  return toMyWorkExtended(raw);
};
const names = new Map([
  ["b-erp", "Triển khai ERP Q4"],
  ["b-close", "Đóng sổ tháng 10"],
]);

describe("due labels", () => {
  it("words overdue, today with and without time, tomorrow, weekday and far dates", () => {
    const at = (y: number, m: number, d: number, h = 0) =>
      new Date(y, m, d, h).toISOString();
    expect(dueLabel(at(2026, 9, 9), FAKE_NOW)).toMatchObject({
      text: "Quá hạn 3 ngày",
      tone: "danger",
    });
    expect(dueLabel(at(2026, 9, 12), FAKE_NOW).text).toBe("Hôm nay");
    expect(dueLabel(at(2026, 9, 12, 17), FAKE_NOW).text).toBe("17:00");
    expect(dueLabel(at(2026, 9, 13), FAKE_NOW).text).toBe("Ngày mai");
    expect(dueLabel(at(2026, 9, 14), FAKE_NOW).text).toBe("Thứ Tư");
    expect(dueLabel(at(2026, 9, 30), FAKE_NOW).text).toBe("30/10");
    expect(dueLabel(null, FAKE_NOW).tone).toBe("none");
  });

  it("Hoãn moves the due to the next day, keeping the time of a future due", () => {
    const today17 = new Date(2026, 9, 12, 17).toISOString();
    expect(new Date(postponedDueAt(today17, FAKE_NOW)).getDate()).toBe(13);
    expect(new Date(postponedDueAt(today17, FAKE_NOW)).getHours()).toBe(17);
    // An overdue or missing due is postponed from today, not from the past.
    const overdue = new Date(2026, 9, 9).toISOString();
    expect(new Date(postponedDueAt(overdue, FAKE_NOW)).getDate()).toBe(13);
    expect(new Date(postponedDueAt(null, FAKE_NOW)).getDate()).toBe(13);
  });
});

describe("calendar", () => {
  it("lays out six Monday-first weeks", () => {
    const grid = monthGrid(2026, 9);
    expect(grid).toHaveLength(6);
    expect(grid[0]![0]!.date.getDay()).toBe(1);
    expect(grid.flat().filter((d) => d.inMonth)).toHaveLength(31);
    expect(grid[0]![0]!.inMonth).toBe(false); // 28 Sep is a filler day
  });

  it("points the presets at today, tomorrow, Sunday and next Monday", () => {
    expect(presetDay("today", FAKE_NOW).getDate()).toBe(12);
    expect(presetDay("tomorrow", FAKE_NOW).getDate()).toBe(13);
    expect(presetDay("end-of-week", FAKE_NOW).getDate()).toBe(18);
    expect(presetDay("next-week", FAKE_NOW).getDate()).toBe(19);
    // On a Sunday "Cuối tuần" is that day and "Tuần sau" the next day.
    const sunday = new Date(2026, 9, 18, 10).getTime();
    expect(presetDay("end-of-week", sunday).getDate()).toBe(18);
    expect(presetDay("next-week", sunday).getDate()).toBe(19);
  });

  it("builds a due with or without a time of day", () => {
    const day = new Date(2026, 9, 12);
    expect(timeOf(dueFromDay(day, null))).toBeNull();
    expect(timeOf(dueFromDay(day, "17:00"))).toBe("17:00");
    expect(sameDay(new Date(dueFromDay(day, "17:00")), day)).toBe(true);
  });
});

describe("format", () => {
  it("greets by the hour with the given name and the date line", () => {
    expect(greetingFor(FAKE_NOW)).toBe("Chào buổi sáng");
    expect(greetingFor(new Date(2026, 9, 12, 15).getTime())).toBe(
      "Chào buổi chiều",
    );
    expect(greetingFor(new Date(2026, 9, 12, 20).getTime())).toBe(
      "Chào buổi tối",
    );
    expect(givenName("Nguyễn Thu Hà")).toBe("Hà");
    expect(dateLine(FAKE_NOW)).toBe("Thứ Hai, 12 tháng 10");
  });

  it("words how long ago", () => {
    expect(
      agoText(new Date(FAKE_NOW - 12 * 60_000).toISOString(), FAKE_NOW),
    ).toBe("12 phút trước");
    expect(
      agoText(new Date(FAKE_NOW - 3 * 3_600_000).toISOString(), FAKE_NOW),
    ).toBe("3 giờ trước");
    expect(
      agoText(new Date(FAKE_NOW - 30 * 3_600_000).toISOString(), FAKE_NOW),
    ).toBe("Hôm qua");
  });
});

describe("My work model", () => {
  it("builds rows, sections and the counts of the filters", async () => {
    const data = await feedOf();
    const rows = toWorkRows(data, names, FAKE_NOW);
    expect(rows).toHaveLength(7);
    expect(rows[0]).toMatchObject({
      key: "ERP-142",
      bucket: "doing",
      priority: "urgent",
      boardName: "Triển khai ERP Q4",
    });
    const sections = toSections(rows, "all");
    expect(sections.map((s) => [s.window, s.rows.length])).toEqual([
      ["overdue", 1],
      ["today", 3],
      ["this-week", 2],
      ["no-date", 1],
    ]);
    expect(filterCounts(rows)).toEqual({
      all: 7,
      doing: 2,
      review: 1,
      urgent: 1,
    });
    expect(toSections(rows, "urgent")).toHaveLength(1);
  });

  it("keeps done items and duplicates out and flags rows to approve", async () => {
    const data = await feedOf();
    const dup = {
      ...data,
      items: [
        ...data.items,
        data.items[0]!,
        {
          ...data.items[1]!,
          id: "x",
          status: {
            optionId: "d",
            label: "Hoàn thành",
            bucket: "done" as const,
          },
        },
      ],
    };
    const rows = toWorkRows(dup, names, FAKE_NOW);
    expect(rows).toHaveLength(7);
    expect(rows.find((r) => r.key === "ERP-138")?.needsApproval).toBe(true);
    expect(
      matchesFilter(
        rows.find((r) => r.key === "ERP-138")!,
        "review",
      ),
    ).toBe(true);
  });
});

describe("row actions (swipe, menu, accessibility)", () => {
  const row = (async () =>
    toWorkRow((await feedOf()).items[1]!, names, FAKE_NOW))();
  const handlers = () => {
    const log: string[] = [];
    return {
      log,
      handlers: {
        onOpen: () => log.push("open"),
        onDone: () => log.push("done"),
        onSnooze: () => log.push("snooze"),
        onReschedule: () => log.push("reschedule"),
      },
    };
  };

  it("maps right to Xong and left to Hoãn and Đổi hạn, and the menu repeats them", async () => {
    const { handlers: h, log } = handlers();
    const set = rowActionSet(await row, h);
    expect(set.start.map((a) => a.label)).toEqual(["Xong"]);
    expect(set.start[0]).toMatchObject({ tone: "success", confirms: true });
    expect(set.end.map((a) => a.label)).toEqual(["Hoãn", "Đổi hạn"]);
    expect(set.menu.map((a) => a.key)).toEqual([
      "open",
      "done",
      "snooze",
      "reschedule",
    ]);
    set.start[0]!.onTrigger();
    set.end[0]!.onTrigger();
    set.end[1]!.onTrigger();
    set.menu.forEach((a) => a.onPress());
    expect(log).toEqual([
      "done",
      "snooze",
      "reschedule",
      "open",
      "done",
      "snooze",
      "reschedule",
    ]);
  });

  it("offers nothing while a write is in flight", async () => {
    const set = rowActionSet(await row, handlers().handlers, true);
    expect([set.start, set.end, set.menu]).toEqual([[], [], []]);
  });
});

describe("optimistic row writes", () => {
  it("done leaves the list, due and status change the row in place", async () => {
    const data = await feedOf();
    const now = new Date(FAKE_NOW).toISOString();
    const done = applyRowOp(data, "it-144", { type: "done" }, now);
    expect(done.items.some((i) => i.id === "it-144")).toBe(false);
    expect(done.done[0]).toMatchObject({ id: "it-144", completedAt: now });
    expect(done.done[0]!.status?.bucket).toBe("done");
    const due = applyRowOp(
      data,
      "it-144",
      { type: "due", dueAt: "2026-10-20T00:00:00.000Z" },
      now,
    );
    expect(due.items.find((i) => i.id === "it-144")?.dueAt).toBe(
      "2026-10-20T00:00:00.000Z",
    );
    const status = applyRowOp(
      data,
      "it-144",
      { type: "status", bucket: "review" },
      now,
    );
    expect(status.items.find((i) => i.id === "it-144")?.status?.bucket).toBe(
      "review",
    );
    expect(applyRowOp(data, "missing", { type: "done" }, now)).toBe(data);
    // The snapshot the caller keeps is never mutated.
    expect(data.items.some((i) => i.id === "it-144")).toBe(true);
  });

  it("tracks pending, failed and conflict per item and settles", () => {
    const op = { type: "done" } as const;
    let ledger = ledgerReducer({}, { type: "start", itemId: "a", op });
    expect(writeCaption(ledger.a)).toBe("Đang lưu…");
    ledger = ledgerReducer(ledger, {
      type: "fail",
      itemId: "a",
      op,
      conflict: false,
    });
    expect(writeCaption(ledger.a)).toBe("Không lưu được");
    ledger = ledgerReducer(ledger, {
      type: "fail",
      itemId: "a",
      op,
      conflict: true,
    });
    expect(writeCaption(ledger.a)).toBe("Đã đổi ở nơi khác — tải lại");
    expect(ledgerReducer(ledger, { type: "settle", itemId: "a" })).toEqual({});
    expect(writeCaption(undefined)).toBeNull();
  });

  it("recognises a refused stale version", () => {
    expect(isConflict({ status: 412 })).toBe(true);
    expect(isConflict({ kind: "conflict" })).toBe(true);
    expect(isConflict({ kind: "network" })).toBe(false);
    expect(isConflict(null)).toBe(false);
  });
});

describe("Spaces model", () => {
  const nodes = [
    {
      id: "s1",
      parentId: null,
      name: "Công nghệ",
      description: null,
      type: "Department",
      visibility: "Private",
      isArchived: false,
      position: "a",
      version: 1,
      createdAt: "",
      access: "Editor",
    },
    {
      id: "s2",
      parentId: "s1",
      name: "Hạ tầng",
      description: null,
      type: "Team",
      visibility: "Workspace",
      isArchived: false,
      position: "a",
      version: 1,
      createdAt: "",
      access: "Editor",
    },
    {
      id: "s3",
      parentId: null,
      name: "Kế toán",
      description: null,
      type: "Department",
      visibility: "Workspace",
      isArchived: false,
      position: "b",
      version: 1,
      createdAt: "",
      access: "Editor",
    },
    {
      id: "s4",
      parentId: null,
      name: "Cũ",
      description: null,
      type: "Department",
      visibility: "Workspace",
      isArchived: true,
      position: "c",
      version: 1,
      createdAt: "",
      access: "Editor",
    },
  ] as never;
  const boards = [
    { id: "b1", title: "Triển khai ERP", spaceId: "s1" },
    { id: "b2", title: "Sổ cái", spaceId: "s3" },
    { id: "b3", title: "Đã lưu trữ", spaceId: "s3", archived: true },
  ];

  it("nests Spaces, counts live Boards and hides archived ones", () => {
    const rows = buildSpaceRows(nodes, boards);
    expect(rows.map((r) => r.name)).toEqual(["Công nghệ", "Kế toán"]);
    expect(rows[0]).toMatchObject({
      subtitle: "Riêng tư · 1 board",
      boards: [{ id: "b1", title: "Triển khai ERP" }],
    });
    expect(rows[0]!.children[0]!.name).toBe("Hạ tầng");
    expect(rows[1]!.subtitle).toBe("Mở cho cả workspace · 1 board");
  });

  it("searches without accents and keeps only what matches", () => {
    expect(buildSpaceRows(nodes, boards, "ke toan").map((r) => r.name)).toEqual(
      ["Kế toán"],
    );
    const byBoard = buildSpaceRows(nodes, boards, "erp");
    expect(byBoard.map((r) => r.name)).toEqual(["Công nghệ"]);
    expect(buildSpaceRows(nodes, boards, "khong co")).toEqual([]);
  });
});

describe("mentions", () => {
  const people = [
    { userId: "u1", name: "Nguyễn Thu Hà" },
    { userId: "u2", name: "Trần Minh Quân" },
  ];

  it("finds the token being typed and suggests people without accents", () => {
    expect(activeMention("chị xem @ng")).toEqual({ query: "ng", start: 8 });
    expect(activeMention("email a@b.c")).toBeNull();
    expect(activeMention("xong rồi ")).toBeNull();
    expect(mentionSuggestions(people, "ha").map((p) => p.userId)).toEqual([
      "u1",
    ]);
    expect(mentionSuggestions(people, "TRAN").map((p) => p.userId)).toEqual([
      "u2",
    ]);
  });

  it("inserts the full name and only sends the people still named", () => {
    const token = activeMention("chị xem @ng")!;
    const text = insertMention("chị xem @ng", token, people[0]!);
    expect(text).toBe("chị xem @Nguyễn Thu Hà ");
    expect(mentionedIn(text, people)).toEqual(["u1"]);
    expect(mentionedIn("chị xem", people)).toEqual([]);
  });

  it("splits a body so known mentions can be drawn in the accent", () => {
    expect(
      splitMentions("@Nguyễn Thu Hà chị xem giúp", ["Nguyễn Thu Hà"]),
    ).toEqual([
      { text: "@Nguyễn Thu Hà", mention: true },
      { text: " chị xem giúp", mention: false },
    ]);
    expect(splitMentions("không ai", ["Hà"])).toEqual([
      { text: "không ai", mention: false },
    ]);
  });
});

describe("item model", () => {
  it("reads the property values of each field type", () => {
    const field = (fieldType: string, extra = {}) =>
      ({
        id: "f",
        boardId: "b",
        name: "F",
        fieldType,
        options: [
          { id: "o1", label: "Một", color: "" },
          { id: "o2", label: "Hai", color: "" },
        ],
        position: 0,
        isHidden: false,
        isSystemField: false,
        ...extra,
      }) as never;
    expect(propertyValues(field("select"), "o1")).toEqual(["Một"]);
    expect(propertyValues(field("multi_select"), ["o1", "o2", "zz"])).toEqual([
      "Một",
      "Hai",
    ]);
    expect(propertyValues(field("number", { unit: "giờ" }), 40)).toEqual([
      "40 giờ",
    ]);
    expect(
      propertyValues(field("person"), ["u1"], new Map([["u1", "Hà"]])),
    ).toEqual(["Hà"]);
    expect(propertyValues(field("text"), "")).toEqual([]);
    expect(propertyValues(field("checkbox"), true)).toEqual(["✓"]);
    expect(propertyValues(field("formula"), 3)).toEqual([]);
  });

  it("strips markdown to the text a phone shows", () => {
    expect(
      plainDescription(
        "## Mục tiêu\n**Chuyển** `dữ liệu`\n- một\n- [hai](http://x)",
      ),
    ).toBe("Mục tiêu\nChuyển dữ liệu\n• một\n• hai");
  });

  it("builds the view: status from the board, properties with values first, the rest hidden", async () => {
    const fake = createFakeWork();
    const card = await fake.services.cards.getCard("it-142");
    const board = await fake.services.boards.getFullBoard("b-erp", {
      workspaceId: "ws-1",
    });
    const view = toItemView(
      card,
      board.fieldDefinitions,
      "Triển khai ERP Q4",
      FAKE_NOW,
    );
    expect(view).toMatchObject({
      key: "ERP-142",
      status: { label: "Đang làm", bucket: "doing" },
      dueText: "09/10 · Quá hạn",
      dueOverdue: true,
      hiddenPropertyCount: 1,
    });
    expect(view.visibleProperties.map((p) => [p.name, p.values])).toEqual([
      ["Phân hệ", ["Kế toán"]],
      ["Ước lượng", ["40 giờ"]],
      ["Người duyệt", []],
    ]);
    expect(view.properties.map((p) => p.name)).toEqual([
      "Phân hệ",
      "Ước lượng",
      "Người duyệt",
      "Ghi chú",
    ]);
    expect(view.labels).toEqual(["Dữ liệu", "Chuyển đổi"]);
  });

  it("chooses the screen state from the read", () => {
    const error = (kind: string) => ({ kind });
    expect(
      itemScreenState({ hasData: false, isLoading: true, error: null }),
    ).toBe("loading");
    expect(
      itemScreenState({ hasData: true, isLoading: false, error: null }),
    ).toBe("ready");
    expect(
      itemScreenState({
        hasData: true,
        isLoading: false,
        error: error("network"),
      }),
    ).toBe("ready");
    expect(
      itemScreenState({
        hasData: false,
        isLoading: false,
        error: error("server"),
      }),
    ).toBe("error");
    // A refusal wins over a copy read before: nothing of the item stays on screen.
    expect(
      itemScreenState({
        hasData: true,
        isLoading: false,
        error: error("forbidden"),
      }),
    ).toBe("forbidden");
    expect(
      itemScreenState({
        hasData: true,
        isLoading: false,
        error: error("not_found"),
      }),
    ).toBe("not-found");
  });
});

describe("thread", () => {
  it("times, words history lines and captions files", () => {
    expect(
      threadTime(new Date(2026, 9, 12, 8, 5).toISOString(), FAKE_NOW),
    ).toBe("08:05");
    expect(
      threadTime(new Date(2026, 9, 11, 8, 5).toISOString(), FAKE_NOW),
    ).toBe("11/10 08:05");
    expect(
      activitySentence({
        id: "h",
        cardId: "c",
        actor: "A",
        action: "x",
        verb: "đổi Hạn chót",
        detail: { kind: "diff", from: "12/10", to: "09/10" },
        createdAt: "",
      }),
    ).toBe("đổi Hạn chót 12/10 → 09/10");
    expect(
      activitySentence({
        id: "h",
        cardId: "c",
        actor: "A",
        action: "tạo việc",
        createdAt: "",
      }),
    ).toBe("tạo việc");
    expect(
      fileCaption({
        name: "a.pdf",
        size: 2_516_582,
        contentType: "application/pdf",
      }),
    ).toBe("PDF · 2,4 MB");
    expect(
      fileCaption({ name: "b.xlsx", size: 860 * 1024, contentType: "" }),
    ).toBe("XLSX · 860 KB");
  });
});
