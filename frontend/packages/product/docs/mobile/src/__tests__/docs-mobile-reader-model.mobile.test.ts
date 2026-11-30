import { describe, expect, it } from "vitest";
import {
  blocksFromWire,
  type Page,
  type PageComment,
} from "@notrelix/docs-core";
import {
  breadcrumbLabels,
  buildCommentThreads,
  buildPageTree,
  buildToc,
  isOpenableUrl,
  timeAgoVi,
} from "../model/reader-model";

const run = (text: string) => ({ v: 1, runs: [{ text, marks: [] }] });
const wire = (id: string, type: string, text: string, parentId?: string) => ({
  id,
  pageId: "p",
  type,
  version: 1,
  createdAt: "2026-11-01T00:00:00Z",
  content: run(text),
  properties: {},
  ...(parentId ? { parentId } : {}),
});

describe("buildToc", () => {
  it("lists top-level headings with their level and skips empty ones", () => {
    const blocks = blocksFromWire([
      wire("a", "Heading1", "Một"),
      wire("b", "Text", "thân bài"),
      wire("c", "Heading2", "  "),
      wire("d", "Heading3", "Ba"),
      wire("e", "Heading2", "Lồng nhau", "b"),
    ]);
    expect(buildToc(blocks)).toEqual([
      { id: "a", level: 1, text: "Một" },
      { id: "d", level: 3, text: "Ba" },
    ]);
  });
});

const page = (id: string, parentId: string | null, title = id): Page =>
  ({ id, parentId, title }) as Page;

describe("buildPageTree", () => {
  const pages = [
    page("root", null),
    page("b", "root"),
    page("a", "root"),
    page("a1", "a"),
    page("x", null),
  ];
  it("starts at the topmost ancestor and keeps children under their parent", () => {
    expect(buildPageTree(pages, "a1", "?").map((r) => [r.id, r.depth])).toEqual(
      [
        ["root", 0],
        ["b", 1],
        ["a", 1],
        ["a1", 2],
      ],
    );
  });
  it("marks the current page and survives a parent cycle", () => {
    const rows = buildPageTree([page("p", "q"), page("q", "p")], "p", "?");
    expect(rows.length).toBeGreaterThan(0);
    expect(buildPageTree(pages, "a", "?").find((r) => r.current)?.id).toBe("a");
  });
  it("names an untitled page and returns nothing for an unknown one", () => {
    expect(
      buildPageTree([page("u", null, "")], "u", "Chưa đặt tên")[0]?.title,
    ).toBe("Chưa đặt tên");
    expect(buildPageTree(pages, "nope", "?")).toEqual([]);
  });
});

const comment = (
  id: string,
  authorId: string,
  createdAt: string,
  parentId?: string,
): PageComment =>
  ({
    id,
    authorId,
    createdAt,
    body: id,
    parentId: parentId ?? null,
  }) as PageComment;

describe("buildCommentThreads", () => {
  it("orders threads and replies oldest first and names authors", () => {
    const threads = buildCommentThreads(
      [
        comment("r2", "u2", "2026-11-03", "t1"),
        comment("t2", "zz", "2026-11-02"),
        comment("t1", "u1", "2026-11-01"),
        comment("r1", "u1", "2026-11-02", "t1"),
      ],
      [{ id: "u1", name: "An" }],
      "Thành viên",
    );
    expect(threads.map((t) => t.comment.id)).toEqual(["t1", "t2"]);
    expect(threads[0]!.replies.map((r) => r.comment.id)).toEqual(["r1", "r2"]);
    expect(threads[0]!.author).toBe("An");
    expect(threads[1]!.author).toBe("Thành viên");
  });
});

describe("timeAgoVi", () => {
  const now = new Date(2026, 10, 30, 18, 0).getTime();
  const at = (d: number, h: number, m: number) =>
    new Date(2026, 10, d, h, m).toISOString();
  it("speaks in the viewer's days", () => {
    expect(timeAgoVi(new Date(now - 20_000).toISOString(), now)).toBe(
      "vừa xong",
    );
    expect(timeAgoVi(at(30, 9, 5), now)).toBe("hôm nay 09:05");
    expect(timeAgoVi(at(29, 16, 20), now)).toBe("hôm qua 16:20");
    expect(timeAgoVi(at(20, 8, 0), now)).toBe("20/11/2026");
    expect(timeAgoVi("not a date", now)).toBe("");
  });
});

describe("breadcrumbLabels and links", () => {
  it("puts the space first and folds hidden ancestors into one crumb", () => {
    expect(
      breadcrumbLabels("Kế toán", [
        { id: "", title: "", icon: null, unavailable: true },
        { id: "q", title: "Quy trình", icon: null },
      ]),
    ).toEqual([
      { id: null, label: "Kế toán" },
      { id: null, label: "…" },
      { id: "q", label: "Quy trình" },
    ]);
    expect(breadcrumbLabels(undefined, [])).toEqual([]);
  });
  it("opens web, mail and phone links and nothing else", () => {
    for (const ok of ["https://a.b", "http://a.b", "mailto:a@b.c", "tel:123"])
      expect(isOpenableUrl(ok)).toBe(true);
    for (const bad of [
      "javascript:alert(1)",
      "file:///etc/passwd",
      "notrelix://x",
      "data:text/html,x",
    ])
      expect(isOpenableUrl(bad)).toBe(false);
  });
});
