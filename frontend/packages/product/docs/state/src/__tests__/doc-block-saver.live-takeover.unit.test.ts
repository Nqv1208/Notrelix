import { describe, expect, it, vi } from "vitest";
import { richText, type BlockDraft } from "@notrelix/docs-core";
import { DocBlockSaver, LIVE_EDITING_CODE } from "../editor/doc-block-saver";

const draft = (text: string): BlockDraft => ({
  id: "a",
  type: "paragraph",
  content: richText([{ text, marks: [] }]),
  properties: {},
  version: 1,
});

describe("a page that went live under a classic editor", () => {
  it("stops saving and hands the unsent text back, without calling it lost access", async () => {
    const onLiveTakeover = vi.fn();
    const onAccessLost = vi.fn();
    const write = vi.fn(async () => {
      throw Object.assign(new Error("live"), {
        status: 409,
        details: { errorCode: LIVE_EDITING_CODE },
      });
    });
    const saver = new DocBlockSaver(
      { write },
      {
        schedule: () => 1,
        cancel: () => undefined,
        onLiveTakeover,
        onAccessLost,
      },
    );
    saver.reset([draft("one")]);
    saver.change([draft("one two")]);

    expect(await saver.flush()).toBe(false);
    saver.change([draft("one two three")]);
    await saver.flush();

    expect(write).toHaveBeenCalledTimes(1);
    expect(onLiveTakeover).toHaveBeenCalledWith([draft("one two")]);
    expect(onAccessLost).not.toHaveBeenCalled();
  });
});
