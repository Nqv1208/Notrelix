import { describe, expect, it, vi } from "vitest";
import { createPageReadStateApi } from "../api/page-read-state.api";
import type { DocsApiClient } from "../api/page.api";
import { testEndpoints } from "./test-endpoints";

describe("page comment read state (UC-COL-G14)", () => {
  it("reads the unread count and marks read up to a comment", async () => {
    const api = {
      get: vi.fn(async (_url: string) => ({
        lastReadCommentId: "c1",
        lastReadAt: "2026-11-29T08:00:00Z",
        unreadCount: 3,
      })),
      post: vi.fn(),
      patch: vi.fn(),
      delete: vi.fn(),
      put: vi.fn(
        async (_url: string, _body: unknown, _options: unknown) => undefined,
      ),
    };
    const readState = createPageReadStateApi(
      api as typeof api & DocsApiClient,
      testEndpoints,
    );

    await expect(readState.get("p1")).resolves.toEqual({
      lastReadCommentId: "c1",
      lastReadAt: "2026-11-29T08:00:00Z",
      unreadCount: 3,
    });
    expect(api.get).toHaveBeenCalledWith("/pages/p1/read-state");

    await readState.markRead("p1", "c4");
    expect(api.put).toHaveBeenCalledWith(
      "/pages/p1/read-state",
      { upToCommentId: "c4" },
      expect.objectContaining({ idempotencyKey: expect.any(String) }),
    );
  });

  it("treats an empty answer as nothing read and nothing unread", async () => {
    const api = {
      get: vi.fn(async (_url: string) => null),
      post: vi.fn(),
      patch: vi.fn(),
      delete: vi.fn(),
    };
    const readState = createPageReadStateApi(
      api as typeof api & DocsApiClient,
      testEndpoints,
    );
    await expect(readState.get("p1")).resolves.toEqual({
      lastReadCommentId: null,
      lastReadAt: null,
      unreadCount: 0,
    });
  });
});
