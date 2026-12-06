import { describe, expect, it, vi } from "vitest";
import { richText, type BlockDraft } from "@notrelix/docs-core";
import {
  DocBlockSaver,
  planBlockWrites,
  type BlockWrite,
  type BlockWriter,
} from "../editor/doc-block-saver";
import { toProducerBlockType } from "../model/block.mapper";

const known = (id: string, text: string, version: number): BlockDraft => ({
  id,
  type: "paragraph",
  content: richText(text ? [{ text, marks: [] }] : []),
  properties: {},
  version,
});
const unknown: BlockDraft = {
  id: "w1",
  type: "unsupported",
  content: richText(),
  properties: {
    unsupported: { type: "Whiteboard", content: { a: 1 }, properties: {} },
  },
  version: 7,
};

describe("saving next to a block type this client does not know", () => {
  it("sends nothing for it when a neighbour changes", () => {
    const stored = [known("a", "one", 1), unknown, known("c", "three", 3)];
    const ops = planBlockWrites(stored, [
      known("a", "one edited", 1),
      unknown,
      known("c", "three", 3),
    ]);
    expect(ops.map((op) => op.id)).toEqual(["a"]);
  });

  it("cannot be stored as a new or retyped block", () => {
    expect(() => toProducerBlockType("unsupported")).toThrow();
    const ops = planBlockWrites(
      [known("a", "x", 1)],
      [known("a", "x", 1), unknown],
    );
    expect(ops).toEqual([]);
  });
});

describe("deleting a block that is already gone", () => {
  it("is not a lost right: the delete is dropped and the save settles", async () => {
    const gone = Object.assign(new Error("gone"), { status: 404 });
    const write = vi.fn().mockRejectedValueOnce(gone).mockResolvedValue([]);
    const writer: BlockWriter = { write };
    const onAccessLost = vi.fn();
    const saver = new DocBlockSaver(writer, {
      onAccessLost,
      schedule: () => 1,
      cancel: () => undefined,
    });
    saver.reset([known("a", "x", 1), known("b", "y", 2)]);
    saver.change([known("a", "x", 1)]);
    await saver.flush();
    expect(onAccessLost).not.toHaveBeenCalled();
    expect(saver.hasPending()).toBe(false);
    expect(write).toHaveBeenCalledTimes(1);
    const sent = write.mock.calls[0]![0] as BlockWrite[];
    expect(sent.map((op) => `${op.op} ${op.id}@${op.expectedVersion}`)).toEqual(
      ["delete b@2"],
    );
  });

  it("keeps the deletes of a refused batch of several, since none of them was applied", async () => {
    const gone = Object.assign(new Error("gone"), { status: 404 });
    const write = vi.fn().mockRejectedValueOnce(gone);
    const onAccessLost = vi.fn();
    const saver = new DocBlockSaver(
      { write },
      { onAccessLost, schedule: () => 1, cancel: () => undefined },
    );
    saver.reset([known("a", "x", 1), known("b", "y", 2), known("c", "z", 3)]);
    saver.change([known("a", "x", 1)]);
    await saver.flush();
    expect(write).toHaveBeenCalledTimes(1);
    expect(saver.hasPending()).toBe(true);
  });
});
