import { describe, expect, it, vi } from "vitest";
import { endpoints, type NotrelixClient } from "@notrelix/contracts";
import { createItemReadStateApi } from "../api/item-read-state.api";

function clientWith(get: (url: string) => Promise<unknown>) {
  const put = vi.fn(
    async (_url: string, _body: unknown, _options: unknown) => undefined,
  );
  const getFn = vi.fn(get);
  const client = {
    api: { get: getFn, put, post: vi.fn(), patch: vi.fn(), delete: vi.fn() },
    endpoints,
  } as unknown as NotrelixClient;
  return { api: createItemReadStateApi(client), get: getFn, put };
}

describe("item comment read state (UC-COL-G14)", () => {
  it("reads the unread count and marks read up to a comment", async () => {
    const { api, get, put } = clientWith(async () => ({
      lastReadCommentId: "c1",
      lastReadAt: "2026-10-12T10:35:00+00:00",
      unreadCount: 3,
    }));

    await expect(api.get("i1")).resolves.toEqual({
      lastReadCommentId: "c1",
      lastReadAt: "2026-10-12T10:35:00+00:00",
      unreadCount: 3,
    });
    expect(get).toHaveBeenCalledWith("/board-items/i1/read-state");

    await api.markRead("i1", "c4");
    expect(put).toHaveBeenCalledWith(
      "/board-items/i1/read-state",
      { upToCommentId: "c4" },
      expect.objectContaining({ idempotencyKey: expect.any(String) }),
    );
  });

  it("treats an empty answer as nothing read and nothing unread", async () => {
    const { api } = clientWith(async () => null);
    await expect(api.get("i1")).resolves.toEqual({
      lastReadCommentId: null,
      lastReadAt: null,
      unreadCount: 0,
    });
  });
});
