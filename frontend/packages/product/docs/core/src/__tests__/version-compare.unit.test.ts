import { describe, expect, it } from "vitest";
import {
  compareVersions,
  diffWords,
  richText,
  type Block,
  type BlockProperties,
  type BlockType,
} from "../index";
import { pairedInOrder } from "../types/paired-in-order";

function block(
  id: string,
  type: BlockType,
  text: string,
  position: number,
  properties: BlockProperties = {},
): Block {
  return {
    id,
    pageId: "p",
    type,
    content: richText([{ text, marks: [] }]),
    properties,
    position,
    parentId: null,
    createdById: "u",
    updatedById: "u",
    createdAt: "",
    updatedAt: "",
  } as Block;
}

const kinds = (result: ReturnType<typeof compareVersions>) =>
  result.rows.map((row) => row.kind);

describe("compareVersions (UC-DCT-J07)", () => {
  it("pairs blocks by id and marks added, removed and changed ones", () => {
    const older = {
      title: "Quy trình",
      blocks: [
        block("a", "paragraph", "Giữ nguyên", 1),
        block("b", "paragraph", "Đối chiếu bản giấy trong 3 ngày", 2),
        block("c", "paragraph", "Lưu bản giấy 10 năm", 3),
      ],
    };
    const newer = {
      title: "Quy trình",
      blocks: [
        block("a", "paragraph", "Giữ nguyên", 1),
        block("b", "paragraph", "Đối chiếu bản điện tử trong 2 ngày", 2),
        block("d", "paragraph", "Trả hoá đơn sai mã số thuế", 3),
      ],
    };
    const result = compareVersions(older, newer);
    expect(kinds(result)).toEqual([
      "same",
      "same",
      "changed",
      "removed",
      "added",
    ]);
    expect(result).toMatchObject({ added: 1, removed: 1, changed: 1 });
  });

  it("marks the words that changed inside a block", () => {
    const { olderParts, newerParts, inlineParts } = diffWords(
      "Đối chiếu bản giấy trong 3 ngày",
      "Đối chiếu bản điện tử trong 2 ngày",
    );
    expect(olderParts.filter((part) => part.change === "removed")).toEqual([
      { text: "giấy", change: "removed" },
      { text: "3", change: "removed" },
    ]);
    expect(newerParts.filter((part) => part.change === "added")).toEqual([
      { text: "điện tử", change: "added" },
      { text: "2", change: "added" },
    ]);
    expect(newerParts.map((part) => part.text).join("")).toBe(
      "Đối chiếu bản điện tử trong 2 ngày",
    );
    expect(inlineParts).toEqual([
      { text: "Đối chiếu bản ", change: "same" },
      { text: "giấy", change: "removed" },
      { text: " ", change: "same" },
      { text: "điện tử", change: "added" },
      { text: " trong ", change: "same" },
      { text: "3", change: "removed" },
      { text: " ", change: "same" },
      { text: "2", change: "added" },
      { text: " ngày", change: "same" },
    ]);
  });

  it("never repeats words when a word is only removed", () => {
    const { inlineParts, newerParts } = diffWords("a b c", "a c");
    expect(inlineParts.map((part) => part.text).join("")).toBe("a b c");
    expect(newerParts.map((part) => part.text).join("")).toBe("a c");
  });

  it("counts a renamed title, a type change and a ticked to-do as changes", () => {
    const result = compareVersions(
      {
        title: "Cũ",
        blocks: [
          block("h", "paragraph", "Phạm vi", 1),
          block("t", "todo", "Chốt danh mục", 2, { checked: false }),
        ],
      },
      {
        title: "Mới",
        blocks: [
          block("h", "heading_2", "Phạm vi", 1),
          block("t", "todo", "Chốt danh mục", 2, { checked: true }),
        ],
      },
    );
    expect(kinds(result)).toEqual(["changed", "changed", "changed"]);
  });

  it("reads a moved block as removed where it was and added where it is", () => {
    const blocks = [
      block("a", "paragraph", "Một", 1),
      block("b", "paragraph", "Hai", 2),
      block("c", "paragraph", "Ba", 3),
    ];
    const moved = [
      block("c", "paragraph", "Ba", 0),
      block("a", "paragraph", "Một", 1),
      block("b", "paragraph", "Hai", 2),
    ];
    const result = compareVersions(
      { title: "T", blocks },
      { title: "T", blocks: moved },
    );
    expect(result.removed).toBe(1);
    expect(result.added).toBe(1);
    expect(result.rows.filter((row) => row.kind === "same")).toHaveLength(3);
  });

  it("finds nothing between two equal versions", () => {
    const blocks = [block("a", "paragraph", "Một", 1)];
    const result = compareVersions(
      { title: "T", blocks },
      { title: "T", blocks },
    );
    expect(result).toMatchObject({ added: 0, removed: 0, changed: 0 });
  });

  it("finds the changed blocks of a long page", () => {
    const many = Array.from({ length: 5000 }, (_, index) =>
      block(`b${index}`, "paragraph", `Đoạn số ${index}`, index),
    );
    const edited = many.map((entry, index) =>
      index % 500 === 0
        ? block(entry.id, "paragraph", `Đoạn số ${index} đã sửa`, index)
        : entry,
    );
    expect(
      compareVersions(
        { title: "T", blocks: many },
        { title: "T", blocks: edited },
      ).changed,
    ).toBe(10);
  });

  // Reads are counted and nothing is timed, so a slow or busy machine gives the same answer. The pairing works on
  // what `compareVersions` copied out of the blocks, so it is counted on its own.
  it.each([
    [
      "comparison",
      (older: readonly Block[], newer: readonly Block[]) =>
        compareVersions(
          { title: "T", blocks: older },
          { title: "T", blocks: newer },
        ),
    ],
    ["pairing", pairedInOrder],
  ])(
    "reads a block as often on a long page as on a short one: the %s",
    (_step, run) => {
      const readsPerBlock = (size: number) => {
        let reads = 0;
        const blocks = Array.from(
          { length: size },
          (_, index) =>
            new Proxy(block(`b${index}`, "paragraph", `Đoạn ${index}`, index), {
              get: (target, key) => {
                reads += 1;
                return Reflect.get(target, key) as unknown;
              },
            }),
        );
        run(blocks, blocks);
        return reads / size;
      };
      const short = readsPerBlock(200);
      expect(short).toBeGreaterThanOrEqual(2);
      expect(readsPerBlock(1600)).toBeCloseTo(short, 1);
    },
  );
});
