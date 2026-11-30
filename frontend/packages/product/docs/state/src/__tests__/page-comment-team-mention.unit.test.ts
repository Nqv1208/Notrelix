import { describe, expect, it, vi } from "vitest";
import { createCommentApi } from "../api/comment.api";
import type { DocsApiClient } from "../api/page.api";
import { testEndpoints } from "./test-endpoints";

describe("page comment team mention (UC-COL-B04)", () => {
  it("sends the named teams and leaves the field out when there are none", async () => {
    const api = {
      get: vi.fn(),
      post: vi.fn(async (_url: string, _body: unknown) => "c1"),
      patch: vi.fn(),
      delete: vi.fn(),
    };
    const comments = createCommentApi(
      api as typeof api & DocsApiClient,
      testEndpoints,
    );

    await comments.create("p1", {
      pageId: "p1",
      body: "@Design",
      mentionTeamIds: ["t1"],
    });
    await comments.create("p1", { pageId: "p1", body: "hi" });

    expect(api.post.mock.calls[0]?.[1]).toEqual({
      contentMd: "@Design",
      mentionedTeamIds: ["t1"],
    });
    expect(api.post.mock.calls[1]?.[1]).toEqual({ contentMd: "hi" });
  });
});
