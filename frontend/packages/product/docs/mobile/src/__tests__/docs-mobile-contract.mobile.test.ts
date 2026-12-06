import { describe, it, expect } from "vitest";
import { blocksFromWire } from "@notrelix/docs-core";

const base = {
  pageId: "p1",
  version: 3,
  createdAt: "2026-10-26T00:00:00Z",
};

describe("docs-mobile contract", () => {
  it("reads a block type this client does not know through the shared decoder, untouched", () => {
    const [known, unknown, video] = blocksFromWire([
      { ...base, id: "b1", type: "Text", content: {}, properties: {} },
      {
        ...base,
        id: "b2",
        type: "Whiteboard",
        content: { shapes: [1, 2] },
        properties: { zoom: 2 },
      },
      { ...base, id: "b3", type: "Video", content: {}, properties: {} },
    ]);
    expect(known?.type).toBe("paragraph");
    expect(unknown?.type).toBe("unsupported");
    expect(unknown?.properties.unsupported).toEqual({
      type: "Whiteboard",
      content: { shapes: [1, 2] },
      properties: { zoom: 2 },
    });
    expect(video?.type).toBe("video");
  });
});
