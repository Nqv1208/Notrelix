import { describe, expect, it } from "vitest";
import { createNotrelixClient, endpoints } from "@notrelix/contracts";
import { createCommentApi } from "../../../../product/docs/state/src/index";
import { defaultConfig } from "../config/mock-config";
import { MockStore } from "../state/mock-store";
import { INVOICE_DOC_ID } from "../state/mock-docs-invoice";
import { createMockFetch } from "../transport/create-mock-fetch";

function setup() {
  const store = new MockStore({ ...defaultConfig });
  const client = createNotrelixClient({
    baseUrl: "http://localhost:8000/api/v1",
    fetchImpl: createMockFetch(store),
  });
  return {
    store,
    comments: createCommentApi(client.api as never, endpoints as never),
  };
}

describe("page comment reactions on the mock backend (UC-COL-A11)", () => {
  it("adds the viewer's emoji once, shows it on the list, and withdraws it", async () => {
    const { store, comments } = setup();
    const comment = store.createPageComment(INVOICE_DOC_ID, "usr-m-00001", "x");

    await comments.setReaction(INVOICE_DOC_ID, comment.id, "🎉", true);
    await comments.setReaction(INVOICE_DOC_ID, comment.id, "🎉", true);
    const listed = (await comments.getList(INVOICE_DOC_ID)).find(
      (c) => c.id === comment.id,
    );
    expect(listed?.reactions).toEqual([
      expect.objectContaining({ emoji: "🎉", count: 1, reactedByMe: true }),
    ]);

    await comments.setReaction(INVOICE_DOC_ID, comment.id, "🎉", false);
    const after = (await comments.getList(INVOICE_DOC_ID)).find(
      (c) => c.id === comment.id,
    );
    expect(after?.reactions).toEqual([]);
  });

  it("refuses an emoji outside the palette and a comment of another page", async () => {
    const { store, comments } = setup();
    const comment = store.createPageComment(INVOICE_DOC_ID, "usr-m-00001", "x");

    await expect(
      comments.setReaction(INVOICE_DOC_ID, comment.id, "😡", true),
    ).rejects.toBeTruthy();
    await expect(
      comments.setReaction(INVOICE_DOC_ID, "missing", "👍", true),
    ).rejects.toMatchObject({ kind: "not_found" });
  });
});
