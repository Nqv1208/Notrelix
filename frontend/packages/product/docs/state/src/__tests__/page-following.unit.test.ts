import { describe, expect, it, vi } from "vitest";
import { createPageFollowingApi } from "../api/page-following.api";
import type { DocsApiClient } from "../api/page.api";
import { testEndpoints } from "./test-endpoints";

function client() {
  const api = {
    get: vi.fn(),
    post: vi.fn(),
    patch: vi.fn(),
    delete: vi.fn(),
    put: vi.fn(),
  };
  return api as typeof api & DocsApiClient;
}

describe("page following (UC-COL-B17)", () => {
  it("reads whether the viewer follows and who does, dropping a follower with no id", async () => {
    const api = client();
    api.get.mockResolvedValue({
      following: true,
      followers: [{ userId: "u1", name: "An" }, { name: "nobody" }],
    });
    const following = await createPageFollowingApi(api, testEndpoints).get(
      "p1",
    );
    expect(api.get).toHaveBeenCalledWith("/pages/p1/following");
    expect(following).toEqual({
      following: true,
      followers: [{ userId: "u1", name: "An" }],
    });
  });

  it("follows with PUT and unfollows with DELETE, each with its own idempotency key", async () => {
    const api = client();
    const following = createPageFollowingApi(api, testEndpoints);
    await following.set("p1", true);
    await following.set("p1", false);
    expect(api.put).toHaveBeenCalledWith("/pages/p1/following", undefined, {
      idempotencyKey: expect.any(String),
    });
    expect(api.delete).toHaveBeenCalledWith("/pages/p1/following", {
      idempotencyKey: expect.any(String),
    });
    const putKey = api.put.mock.calls[0]?.[2]?.idempotencyKey;
    const deleteKey = api.delete.mock.calls[0]?.[1]?.idempotencyKey;
    expect(putKey).not.toBe(deleteKey);
  });

  it("reads an empty answer as not following", async () => {
    const api = client();
    api.get.mockResolvedValue(null);
    expect(await createPageFollowingApi(api, testEndpoints).get("p1")).toEqual({
      following: false,
      followers: [],
    });
  });
});
