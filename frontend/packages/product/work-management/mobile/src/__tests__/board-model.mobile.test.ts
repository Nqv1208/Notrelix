import { describe, expect, it } from "vitest";
import type { Card, KanbanStatusLane } from "@notrelix/work-management-core";
import {
  applyFilters,
  dayKeyOf,
  dayMarks,
  doneLane,
  filterCounts,
  groupByDueDay,
  matchesFilter,
  monthWindow,
  nextSort,
  sortCards,
  toCardView,
  toLaneViews,
  weekDays,
} from "../model/board-model";
import { cardActionSet, type CardHandlers } from "../model/board-actions";
import { spaceNameOfBoard } from "../model/spaces-model";

/** Monday 12 October 2026, 09:30 local. */
const NOW = new Date(2026, 9, 12, 9, 30).getTime();
const at = (d: number, h = 0) => new Date(2026, 9, d, h).toISOString();

const card = (over: Partial<Card> & { id: string }): Card =>
  ({
    listId: "g",
    boardId: "b",
    workspaceId: "w",
    title: over.id,
    position: 0,
    status: "st-todo",
    statusOptionId: "st-todo",
    isArchived: false,
    isDeleted: false,
    members: [],
    labels: [],
    checklists: [],
    fieldValues: {},
    _count: { comments: 0, attachments: 0, checklistItems: 0 },
    createdAt: at(1),
    version: 1,
    ...over,
  }) as Card;

const lane = (
  optionId: string | null,
  category: KanbanStatusLane["category"],
  cards: Card[],
  over: Partial<KanbanStatusLane> = {},
): KanbanStatusLane => ({
  optionId,
  name: optionId ?? "",
  category,
  color: null,
  cards,
  total: cards.length,
  ...over,
});

const lanes = toLaneViews(
  [
    lane("st-todo", "todo", [
      card({
        id: "a",
        dueAt: at(9),
        priority: "urgent",
        members: [
          { id: "m", userId: "me", name: "Tôi", initials: "T", color: "" },
        ],
      }),
      card({ id: "b", dueAt: at(14), priority: "low" }),
    ]),
    lane("st-doing", "in_progress", [card({ id: "c", dueAt: at(12, 17) })], {
      filteredTotal: 4,
      hasMore: true,
    }),
    lane("st-done", "done", [
      card({ id: "d", dueAt: at(2), priority: "urgent" }),
    ]),
    lane(null, null, []),
  ],
  NOW,
);

describe("board model", () => {
  it("maps lanes to buckets, names the lane without a status and keeps the server's size and 'more'", () => {
    expect(lanes.map((l) => [l.key, l.bucket, l.total, l.hasMore])).toEqual([
      ["st-todo", "todo", 2, false],
      ["st-doing", "doing", 4, true],
      ["st-done", "done", 1, false],
      ["none", "todo", 0, false],
    ]);
    expect(lanes[3]!.name).toBe("Chưa có trạng thái");
  });

  it("builds a card view: due word, overdue, day key, people and counts", () => {
    const view = lanes[0]!.cards[0]!;
    expect(view.due.text).toBe("Quá hạn 3 ngày");
    expect(view.overdue).toBe(true);
    expect(view.dueDay).toBe("2026-10-09");
    expect(view.assignees).toEqual([{ userId: "me", name: "Tôi" }]);
    const done = lanes[2]!.cards[0]!;
    expect(done.overdue).toBe(false); // finished work is never overdue
    expect(
      toCardView(
        card({ id: "x", checklistProgress: { done: 0, total: 0 } }),
        "todo",
        NOW,
      ).checklist,
    ).toBeNull();
  });

  it("filters by person, overdue, urgent and this week; chips combine and never widen", () => {
    const [a, b, c, d] = lanes.flatMap((l) => l.cards);
    expect(matchesFilter(a!, "mine", "me", NOW)).toBe(true);
    expect(matchesFilter(b!, "mine", "me", NOW)).toBe(false);
    expect(matchesFilter(a!, "overdue", "me", NOW)).toBe(true);
    expect(matchesFilter(d!, "overdue", "me", NOW)).toBe(false);
    expect(matchesFilter(d!, "urgent", "me", NOW)).toBe(false); // done
    expect(matchesFilter(a!, "urgent", "me", NOW)).toBe(true);
    expect(matchesFilter(c!, "week", "me", NOW)).toBe(true);
    expect(matchesFilter(b!, "week", "me", NOW)).toBe(true); // Wednesday 14
    expect(weekDays(NOW)).toEqual({ from: "2026-10-12", to: "2026-10-18" });
    const both = applyFilters(lanes, ["mine", "urgent"], "me", NOW);
    expect(both.flatMap((l) => l.cards.map((x) => x.id))).toEqual(["a"]);
    expect(both[0]!.total).toBe(1);
    expect(applyFilters(lanes, [], "me", NOW).map((l) => l.total)).toEqual(
      lanes.map((l) => l.total),
    );
    expect(filterCounts(lanes, "me", NOW)).toEqual({
      mine: 1,
      overdue: 1,
      urgent: 1,
      week: 2,
    });
  });

  it("sorts by due day or priority, none first / last, and cycles the choice", () => {
    const cards = lanes.flatMap((l) => l.cards);
    expect(sortCards(cards, "due").map((x) => x.id)).toEqual([
      "d",
      "a",
      "c",
      "b",
    ]);
    expect(
      sortCards(cards, "priority")
        .map((x) => x.id)
        .slice(0, 2),
    ).toEqual(["a", "d"]);
    expect(sortCards(cards, "lane").map((x) => x.id)).toEqual([
      "a",
      "b",
      "c",
      "d",
    ]);
    expect(nextSort("lane")).toBe("due");
    expect(nextSort("priority")).toBe("lane");
  });

  it("finds the Done lane a swipe 'Xong' moves a card to", () => {
    expect(doneLane(lanes)?.optionId).toBe("st-done");
    expect(doneLane(lanes.filter((l) => l.bucket !== "done"))).toBeUndefined();
  });

  it("reads one month as day keys and groups the cards by due day", () => {
    expect(monthWindow(2026, 9)).toEqual({
      from: "2026-10-01",
      to: "2026-10-31",
    });
    expect(monthWindow(2026, 1)).toEqual({
      from: "2026-02-01",
      to: "2026-02-28",
    });
    const byDay = groupByDueDay(lanes);
    expect(byDay.get("2026-10-12")?.map((x) => x.id)).toEqual(["c"]);
    expect(dayMarks(byDay.get("2026-10-09"))).toEqual({
      count: 1,
      overdue: true,
    });
    expect(dayMarks(undefined)).toEqual({ count: 0, overdue: false });
    expect(dayKeyOf(new Date(2026, 0, 5))).toBe("2026-01-05");
  });

  it("offers the actions a level may take: the same set for swipe and menu", () => {
    const noop = () => {};
    const handlers: CardHandlers = {
      onOpen: noop,
      onDone: noop,
      onSnooze: noop,
      onReschedule: noop,
      onAssign: noop,
      onStatus: noop,
      onComment: noop,
      onCopyLink: noop,
    };
    const view = lanes[0]!.cards[1]!;
    const editor = cardActionSet(view, handlers, "edit", true);
    expect(editor.start.map((a) => a.key)).toEqual(["done"]);
    expect(editor.end.map((a) => a.key)).toEqual(["snooze", "reschedule"]);
    expect(editor.menu.map((a) => a.key)).toEqual([
      "open",
      "done",
      "assign",
      "reschedule",
      "status",
      "comment",
      "follow",
      "copy-link",
    ]);
    const commenter = cardActionSet(view, handlers, "comment", true);
    expect(commenter.start).toEqual([]);
    expect(commenter.menu.map((a) => a.key)).toEqual([
      "open",
      "comment",
      "follow",
      "copy-link",
    ]);
    expect(
      cardActionSet(view, handlers, "view", true).menu.map((a) => a.key),
    ).toEqual(["open", "follow", "copy-link"]);
    // No Done status on the board: no "Xong".
    expect(cardActionSet(view, handlers, "edit", false).start).toEqual([]);
    // A write in flight offers nothing.
    expect(cardActionSet(view, handlers, "edit", true, true).menu).toEqual([]);
    // A finished card has no "Xong".
    expect(
      cardActionSet(lanes[2]!.cards[0]!, handlers, "edit", true).start,
    ).toEqual([]);
  });

  it("finds the Space that holds a board, however deep", () => {
    const rows = [
      {
        id: "s1",
        name: "Công nghệ",
        isPrivate: false,
        subtitle: "",
        boards: [{ id: "b1", title: "x" }],
        children: [
          {
            id: "s2",
            name: "Hạ tầng",
            isPrivate: false,
            subtitle: "",
            boards: [{ id: "b2", title: "y" }],
            children: [],
          },
        ],
      },
    ];
    expect(spaceNameOfBoard(rows, "b1")).toBe("Công nghệ");
    expect(spaceNameOfBoard(rows, "b2")).toBe("Hạ tầng");
    expect(spaceNameOfBoard(rows, "zz")).toBeNull();
  });
});
