import { describe, expect, it } from "vitest";
import { toCommandSearch } from "../use-command-search";

describe("toCommandSearch", () => {
  it("answers empty lists for no body", () => {
    const none = { work: [], docs: [], boards: [], comments: [] };
    expect(toCommandSearch(null)).toEqual(none);
    expect(toCommandSearch({})).toEqual(none);
  });

  it("maps the producer rows and fills what the row leaves out", () => {
    const dto = toCommandSearch({
      work: [
        {
          id: "i1",
          boardId: "b1",
          title: "Hóa đơn",
          boardName: "Kế toán",
          key: "ERP-1",
          mine: true,
          statusName: "Doing",
          statusCategory: "in_progress",
          match: { kind: "title", snippet: null },
        },
        {
          id: "i2",
          boardId: "b1",
          title: "Prepare launch",
          match: { kind: "child", snippet: "Invoice template" },
        },
        // No id: dropped.
        { title: "Broken", boardId: "b1" },
      ],
      docs: [
        {
          id: "d1",
          title: "Quy trình",
          location: "Handbook / Finance",
          editedByName: "An",
          match: { kind: "title" },
        },
      ],
      boards: [{ id: "b1", name: "Kế toán", matchedItems: 2 }, { name: "x" }],
    });

    expect(dto.work).toHaveLength(2);
    expect(dto.work[0]).toMatchObject({
      id: "i1",
      key: "ERP-1",
      mine: true,
      statusCategory: "in_progress",
      assigneeName: null,
      dueAt: null,
      match: { kind: "title" },
    });
    expect(dto.work[1]).toMatchObject({
      mine: false,
      boardName: "",
      match: { kind: "child", snippet: "Invoice template" },
    });
    expect(dto.docs).toEqual([
      {
        id: "d1",
        title: "Quy trình",
        spaceId: null,
        location: "Handbook / Finance",
        editedAt: null,
        editedByName: "An",
        match: { kind: "title" },
      },
    ]);
    expect(dto.boards).toEqual([
      { id: "b1", name: "Kế toán", spaceId: null, matchedItems: 2 },
    ]);
  });

  it("treats a child match without text as a title match", () => {
    const dto = toCommandSearch({
      work: [{ id: "i", boardId: "b", match: { kind: "child" } }],
    });
    expect(dto.work[0]?.match).toEqual({ kind: "title" });
  });

  it("maps comments on an Item or a Doc and drops a row it cannot open (UC-COL-G16)", () => {
    const dto = toCommandSearch({
      comments: [
        {
          id: "c1",
          authorName: "Lý Thu Trang",
          snippet: "…đối chiếu xong",
          createdAt: "2026-10-12T01:30:00Z",
          targetKind: "item",
          targetId: "i1",
          targetKey: "KT-91",
          targetTitle: "Công nợ",
          boardId: "b1",
          spaceId: "s1",
        },
        {
          id: "c2",
          snippet: "…đối chiếu lại",
          createdAt: "2026-10-11T02:15:00Z",
          targetKind: "page",
          targetId: "p1",
          targetTitle: "Quy trình",
        },
        // An Item comment without its Board, and an unknown kind, cannot open.
        {
          id: "c3",
          snippet: "x",
          createdAt: "2026-10-11T00:00:00Z",
          targetKind: "item",
          targetId: "i2",
        },
        {
          id: "c4",
          snippet: "x",
          createdAt: "2026-10-11T00:00:00Z",
          targetKind: "chat",
          targetId: "m1",
        },
      ],
    });
    expect(dto.comments).toEqual([
      {
        id: "c1",
        authorName: "Lý Thu Trang",
        snippet: "…đối chiếu xong",
        createdAt: "2026-10-12T01:30:00Z",
        target: {
          kind: "item",
          id: "i1",
          key: "KT-91",
          title: "Công nợ",
          boardId: "b1",
        },
        spaceId: "s1",
      },
      {
        id: "c2",
        authorName: null,
        snippet: "…đối chiếu lại",
        createdAt: "2026-10-11T02:15:00Z",
        target: { kind: "page", id: "p1", title: "Quy trình" },
        spaceId: null,
      },
    ]);
  });
});
