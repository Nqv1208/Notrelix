import { afterEach, describe, expect, it, vi } from "vitest";
import {
  completeItem,
  createAssignedItem,
  setItemDue,
} from "./work-feed-item-writes";
import { newIdempotencyKey } from "./idempotency-key";
import { toHomeFeed, toMyWorkExtended } from "./work-feed";

describe("newIdempotencyKey", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("uses randomUUID when the engine has it", () => {
    vi.stubGlobal("crypto", { randomUUID: () => "from-crypto" });
    expect(newIdempotencyKey()).toBe("from-crypto");
  });

  it("falls back to a v4-shaped key on an engine without it", () => {
    vi.stubGlobal("crypto", undefined);
    const key = newIdempotencyKey();
    expect(key).toMatch(
      /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/,
    );
    expect(newIdempotencyKey()).not.toBe(key);
  });
});

describe("feed mappers", () => {
  it("keeps items with an id and board, reads status, priority and relations", () => {
    const dto = toMyWorkExtended({
      items: [
        {
          id: "i1",
          boardId: "b1",
          name: "A",
          version: 3,
          status: { optionId: "o", label: "Đang làm", bucket: "doing" },
          priority: { label: "Khẩn" },
          relations: ["assigned", "approver", "other"],
        },
        { id: "no-board" },
      ],
    } as never);
    expect(dto.items).toHaveLength(1);
    expect(dto.items[0]).toMatchObject({
      version: 3,
      priority: "urgent",
      status: { bucket: "doing" },
      relations: ["assigned", "approver"],
    });
    expect(toMyWorkExtended(null)).toEqual({
      items: [],
      done: [],
      waiting: [],
      departments: {},
    });
  });

  it("drops home replies without an actor or target", () => {
    const home = toHomeFeed({
      replies: [
        {
          id: "r",
          kind: "approval",
          actor: { id: "u", name: "A" },
          createdAt: "t",
          target: { id: "i", title: "T" },
        },
        { id: "bad", kind: "mention" },
      ],
    } as never);
    expect(home.replies.map((r) => r.id)).toEqual(["r"]);
  });
});

describe("item writes", () => {
  const api = () => {
    const calls: {
      method: string;
      url: string;
      body: unknown;
      key?: string;
    }[] = [];
    const record =
      (method: string) =>
      async (
        url: string,
        body: unknown,
        options?: { idempotencyKey?: string },
      ) => {
        calls.push({ method, url, body, key: options?.idempotencyKey });
      };
    return {
      calls,
      api: { post: record("post"), patch: record("patch") } as never,
    };
  };

  it("completes with the version the row showed and an idempotency key", async () => {
    const { calls, api: client } = api();
    await completeItem(client, { itemId: "i1", expectedVersion: 4 });
    expect(calls[0]).toMatchObject({
      method: "post",
      url: "/board-items/i1/complete",
      body: { expectedVersion: 4 },
    });
    expect(calls[0]!.key).toBeTruthy();
  });

  it("sets and clears a due date with the seen version", async () => {
    const { calls, api: client } = api();
    await setItemDue(client, {
      itemId: "i1",
      dueAt: "2026-10-13T00:00:00.000Z",
      expectedVersion: 2,
    });
    await setItemDue(client, { itemId: "i1", dueAt: null, expectedVersion: 3 });
    expect(calls.map((c) => c.body)).toEqual([
      {
        dueDate: "2026-10-13T00:00:00.000Z",
        startDate: null,
        expectedVersion: 2,
      },
      { dueDate: null, startDate: null, expectedVersion: 3 },
    ]);
    expect(calls[0]!.url).toBe("/board-items/i1/due-date");
  });
});

describe("createAssignedItem", () => {
  const board = {
    lists: [{ id: "g-1" }],
    columns: [
      {
        fieldType: "status",
        options: [
          { id: "st-todo", category: "todo" },
          { id: "st-doing", category: "in_progress" },
        ],
      },
    ],
  };
  const fakeApi = () => {
    const calls: { method: string; url: string; body?: unknown }[] = [];
    const api = {
      get: async () => board,
      post: async (url: string, body?: unknown) => {
        calls.push({ method: "post", url, body });
        return url.endsWith("/items")
          ? { id: "n1", version: 1 }
          : { version: 2 };
      },
      patch: async (url: string, body?: unknown) => {
        calls.push({ method: "patch", url, body });
        return { version: 3 };
      },
    };
    return { api: api as never, calls };
  };

  it("starts in the board's To do option unless told otherwise", async () => {
    const { api, calls } = fakeApi();
    await createAssignedItem(api, { boardId: "b", name: "x", userId: "u" });
    expect(calls.at(-1)).toMatchObject({
      method: "patch",
      url: "/board-items/n1/status",
      body: { status: "st-todo", expectedVersion: 2 },
    });
  });

  it("starts in the chosen status option, with the version the assign answered", async () => {
    const { api, calls } = fakeApi();
    await createAssignedItem(api, {
      boardId: "b",
      name: "x",
      userId: "u",
      statusOptionId: "st-doing",
    });
    expect(calls.at(-1)).toMatchObject({
      url: "/board-items/n1/status",
      body: { status: "st-doing", expectedVersion: 2 },
    });
  });
});
