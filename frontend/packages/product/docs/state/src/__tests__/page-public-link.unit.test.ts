import { describe, expect, it, vi } from "vitest";
import { createCommentApi } from "../api/comment.api";
import type { DocsApiClient } from "../api/page.api";
import { createPublicPageApi } from "../api/public-page.api";
import { mapComment } from "../model/comment.mapper";
import { testEndpoints } from "./test-endpoints";

function client() {
  const api = { get: vi.fn(), post: vi.fn(), patch: vi.fn(), delete: vi.fn() };
  return api as typeof api & DocsApiClient;
}

describe("a page's public link", () => {
  it("lists only public links, as metadata", async () => {
    const api = client();
    api.get.mockResolvedValue([
      {
        id: "a",
        accessMode: "Public",
        level: "Viewer",
        isEnabled: true,
        expiresAt: "2026-12-20T00:00:00Z",
        createdAt: "2026-12-06T00:00:00Z",
      },
      {
        id: "b",
        accessMode: "WorkspaceOnly",
        level: "Viewer",
        isEnabled: true,
      },
    ]);

    const links = await createPublicPageApi(api, testEndpoints).list("p1");

    expect(api.get).toHaveBeenCalledWith(
      "/resources/documents.page/p1/share-links",
    );
    expect(links).toEqual([
      {
        id: "a",
        createdAt: "2026-12-06T00:00:00Z",
        expiresAt: "2026-12-20T00:00:00Z",
      },
    ]);
  });

  it("makes a read-only public link that ends, and returns the token once", async () => {
    const api = client();
    api.post.mockResolvedValue({ shareLink: { id: "a" }, rawToken: "tok" });
    const before = Date.now();

    const token = await createPublicPageApi(api, testEndpoints).create("p1", 7);

    expect(token).toBe("tok");
    const [url, body] = api.post.mock.calls[0] as [
      string,
      { level: string; accessMode: string; expiresAt: string },
    ];
    expect(url).toBe("/resources/documents.page/p1/share-links");
    expect(body.level).toBe("Viewer");
    expect(body.accessMode).toBe("Public");
    expect(Date.parse(body.expiresAt) - before).toBeGreaterThan(
      6.9 * 86_400_000,
    );
  });

  it("revokes one link", async () => {
    const api = client();
    await createPublicPageApi(api, testEndpoints).revoke("p1", "a");
    expect(api.delete).toHaveBeenCalledWith(
      "/resources/documents.page/p1/share-links/a",
    );
  });

  it("rotates one link and returns the new token, the only copy there will be", async () => {
    const api = client();
    api.post.mockResolvedValue({
      shareLink: { id: "a" },
      rawToken: "new-token",
    });
    const token = await createPublicPageApi(api, testEndpoints).rotate(
      "p1",
      "a",
    );
    expect(token).toBe("new-token");
    expect(api.post).toHaveBeenCalledWith(
      "/resources/documents.page/p1/share-links/a/rotate",
      {},
    );
  });

  it("reads the visitor's page by token alone, as read-only blocks", async () => {
    const api = client();
    api.get.mockResolvedValue({
      title: "Roadmap",
      icon: "📄",
      updatedAt: null,
      blocks: [
        {
          id: "b1",
          parentId: null,
          type: "Heading1",
          content: { v: 1, runs: [{ text: "Hi", marks: [] }] },
          properties: {},
          position: "a0",
        },
      ],
    });

    const page = await createPublicPageApi(api, testEndpoints).read("tok");

    expect(api.get).toHaveBeenCalledWith("/public/pages/tok");
    expect(page.title).toBe("Roadmap");
    expect(page.blocks.map((block) => block.type)).toEqual(["heading_1"]);
  });
});

describe("a moderator's delete and a restore", () => {
  it("carries the server's canDelete onto the comment", () => {
    const base = {
      id: "c",
      userId: "u",
      contentMd: "x",
      createdAt: "2026-12-06T00:00:00Z",
      isEdited: false,
    };
    expect(mapComment({ ...base, canDelete: true }, "p").canDelete).toBe(true);
    expect(mapComment(base, "p").canDelete).toBeUndefined();
  });

  it("restores through the Collaboration route", async () => {
    const api = client();
    await createCommentApi(api, testEndpoints).restore("c1");
    expect(api.post).toHaveBeenCalledWith("/comments/c1/restore", {});
  });
});
