import { describe, expect, it } from "vitest";

import type { BlockDraft } from "@notrelix/docs-core";

import {
  diffSegments,
  draftRecoveryText,
  markQuotes,
  parseSegments,
  plainText,
  serializeSegments,
  taskIdsOf,
  taskToken,
} from "../doc-page-text";
import { TASK_144 } from "../../verification/docs-ui-fixtures";

describe("document inline text", () => {
  it("round-trips task references through the stored text", () => {
    const stored = `Theo dõi tại ${taskToken("t-1")} và ${taskToken("t-2")}.`;
    const segments = parseSegments(stored, (id) => ({ ...TASK_144, id }));

    expect(segments.map((segment) => segment.kind)).toEqual([
      "text",
      "task",
      "text",
      "task",
      "text",
    ]);
    expect(serializeSegments(segments)).toBe(stored);
    expect(taskIdsOf(stored)).toEqual(["t-1", "t-2"]);
  });

  it("marks the first occurrence of an anchored quote only", () => {
    const marked = markQuotes(
      [{ kind: "text", text: "trong 2 ngày, thật sự trong 2 ngày" }],
      ["trong 2 ngày"],
    );

    expect(marked.map((segment) => segment.kind)).toEqual(["mark", "text"]);
    expect(plainText(marked)).toBe("trong 2 ngày, thật sự trong 2 ngày");
  });

  it("drops removed text when serializing a compare view", () => {
    expect(
      serializeSegments([
        { kind: "text", text: "quá " },
        { kind: "del", text: "1%" },
        { kind: "ins", text: "0,5%" },
      ]),
    ).toBe("quá 0,5%");
  });

  it("compares a version word by word, joining a changed phrase", () => {
    const segments = diffSegments(
      "Hoá đơn sai lệch quá 1% chuyển cho kế toán trưởng duyệt.",
      "Hoá đơn sai lệch quá 0,5% chuyển cho trưởng nhóm duyệt.",
    );
    expect(segments).toEqual([
      { kind: "text", text: "Hoá đơn sai lệch quá " },
      { kind: "del", text: "1%" },
      { kind: "text", text: " " },
      { kind: "ins", text: "0,5%" },
      { kind: "text", text: " chuyển cho " },
      { kind: "del", text: "kế toán trưởng" },
      { kind: "text", text: " " },
      { kind: "ins", text: "trưởng nhóm" },
      { kind: "text", text: " duyệt." },
    ]);
  });

  it("compares equal texts as plain text and pure additions as ins", () => {
    expect(diffSegments("giữ nguyên", "giữ nguyên")).toEqual([
      { kind: "text", text: "giữ nguyên" },
    ]);
    expect(diffSegments("một", "một hai")).toEqual([
      { kind: "text", text: "một" },
      { kind: "ins", text: " hai" },
    ]);
  });
});

describe("draft recovery text", () => {
  const cell = (text: string) => ({ runs: [{ text, marks: [] }] });
  it("keeps a stale table's cells row by row, tab-separated, so no cell is lost", () => {
    const draft = {
      id: "t1",
      type: "table",
      content: { v: 1, runs: [] },
      properties: {
        table: {
          rows: [
            [cell("Name"), cell("Owner")],
            [cell("Invoice"), cell("An")],
          ],
          headerRow: true,
          colWidths: [null, null],
        },
      },
    } as unknown as BlockDraft;
    expect(draftRecoveryText(draft)).toBe("Name\tOwner\nInvoice\tAn");
  });

  it("keeps a text block's own runs", () => {
    const draft = {
      id: "p1",
      type: "paragraph",
      content: { v: 1, runs: [{ text: "Pay the invoice", marks: [] }] },
      properties: {},
    } as unknown as BlockDraft;
    expect(draftRecoveryText(draft)).toBe("Pay the invoice");
  });
});
