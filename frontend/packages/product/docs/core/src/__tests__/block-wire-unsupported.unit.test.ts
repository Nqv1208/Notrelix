import { describe, expect, it } from "vitest";
import {
  blockFromWire,
  blocksFromWire,
  draftOfBlock,
  encodeContent,
  encodeProperties,
  diffBlockDrafts,
  type BlockWireDto,
} from "../index";

const base = { pageId: "p1", version: 4, createdAt: "2026-12-01T00:00:00Z" };
const whiteboard: BlockWireDto = {
  ...base,
  id: "w1",
  type: "Whiteboard",
  content: { shapes: [{ x: 1 }] },
  properties: { zoom: 2, nested: { a: [1, 2] } },
};

describe("a block type this client does not know", () => {
  it("is kept as an unsupported block with its wire type, content and properties untouched", () => {
    const block = blockFromWire(whiteboard, 1000);
    expect(block.type).toBe("unsupported");
    expect(block.type).not.toBe("paragraph");
    expect(block.properties.unsupported).toEqual({
      type: "Whiteboard",
      content: whiteboard.content,
      properties: whiteboard.properties,
    });
    expect(block.version).toBe(4);
  });

  it("round-trips through the draft unchanged and never produces a write", () => {
    const block = blockFromWire(whiteboard, 1000);
    const draft = draftOfBlock(block);
    expect(draft.properties.unsupported).toEqual(block.properties.unsupported);
    // Even a draft whose payload was altered is never an update.
    const altered = {
      ...draft,
      properties: {
        unsupported: { type: "Whiteboard", content: {}, properties: {} },
      },
    };
    const diff = diffBlockDrafts([draft], [altered]);
    expect(diff.updates).toEqual([]);
    expect(diff.creates).toEqual([]);
  });

  it("keeps its place in the list among known blocks", () => {
    const list = blocksFromWire([
      { ...base, id: "a", type: "Text", content: {}, properties: {} },
      whiteboard,
      { ...base, id: "c", type: "Text", content: {}, properties: {} },
    ]);
    expect(list.map((block) => block.type)).toEqual([
      "paragraph",
      "unsupported",
      "paragraph",
    ]);
  });
});

describe("a video block", () => {
  it("reads and writes its attachment and caption, nothing else", () => {
    const block = blockFromWire(
      {
        ...base,
        id: "v1",
        type: "Video",
        content: {},
        properties: {
          attachmentId: "att-1",
          width: 640,
          caption: [{ text: "Demo", marks: [] }],
        },
      },
      1000,
    );
    expect(block.type).toBe("video");
    expect(block.properties.attachmentId).toBe("att-1");
    expect(block.properties.caption).toBe("Demo");
    expect(block.properties.width).toBeUndefined();
    const draft = draftOfBlock(block);
    expect(encodeContent(draft)).toEqual({});
    expect(encodeProperties(draft)).toEqual({
      attachmentId: "att-1",
      caption: [{ text: "Demo", marks: [] }],
    });
  });
});
