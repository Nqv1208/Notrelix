import { describe, expect, it, vi } from "vitest";
import { endpoints, type NotrelixClient } from "@notrelix/contracts";
import { createCommentApi } from "../api/item-comments.api";

function clientWith(
  post = vi.fn(
    async (_url: string, _body: unknown, _options: unknown) => "c-1",
  ),
) {
  const client = {
    api: { post, get: vi.fn(), patch: vi.fn(), delete: vi.fn() },
    endpoints,
  } as unknown as NotrelixClient;
  return { api: createCommentApi(client), post };
}

describe("item comment team mention (UC-COL-B04)", () => {
  it("sends the named teams beside the named people", async () => {
    const { api, post } = clientWith();
    await api.createCardUpdate({
      cardId: "i1",
      body: "@Design look",
      mentionUserIds: ["u1"],
      mentionTeamIds: ["t1"],
      attachmentIds: [],
    });
    expect(post).toHaveBeenCalledWith(
      "/board-items/i1/comments",
      expect.objectContaining({
        mentionedUserIds: ["u1"],
        mentionedTeamIds: ["t1"],
      }),
      {},
    );
  });

  it("sends no team field when the comment names no team", async () => {
    const { api, post } = clientWith();
    await api.createCardUpdate({
      cardId: "i1",
      body: "hi",
      mentionUserIds: [],
      attachmentIds: [],
    });
    expect(post.mock.calls[0]?.[1]).toMatchObject({
      mentionedTeamIds: undefined,
    });
  });
});
