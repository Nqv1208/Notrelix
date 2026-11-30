import { describe, expect, it } from "vitest";
import type { ShellApi } from "../ports";
import {
  fetchAttention,
  fetchChatUnreadConversations,
  fetchInboxSummary,
  fetchMyWork,
  fetchSpaces,
  fetchWorkspaces,
  searchWorkspace,
} from "../shell-api";

function fakeApi(
  routes: Record<string, unknown>,
): ShellApi & { calls: string[] } {
  const calls: string[] = [];
  return {
    calls,
    async get<T>(path: string): Promise<T> {
      calls.push(path);
      const key = Object.keys(routes).find((k) => path.startsWith(k));
      if (!key) throw new Error(`unexpected ${path}`);
      const value = routes[key];
      if (value instanceof Error) throw value;
      return value as T;
    },
  };
}

describe("shell reads", () => {
  it("lists the person's workspaces without archived ones", async () => {
    const api = fakeApi({
      "/workspaces": [
        { id: "a", name: "A", memberCount: 3 },
        { id: "b", name: "B", isArchived: true },
        { name: "no id" },
      ],
    });
    expect(await fetchWorkspaces(api)).toEqual([
      { id: "a", name: "A", memberCount: 3 },
    ]);
  });

  it("reads unread and the mention flag for every workspace in one call", async () => {
    const api = fakeApi({
      "/inbox/summary": {
        total: 7,
        perWorkspace: [
          { workspaceId: "a", unread: 5, hasMention: true },
          { workspaceId: "b", unread: 2 },
        ],
      },
    });
    const summary = await fetchInboxSummary(api);
    expect(api.calls).toEqual(["/inbox/summary"]);
    expect(summary.total).toBe(7);
    expect(summary.perWorkspace).toEqual([
      { workspaceId: "a", unread: 5, hasMention: true },
      { workspaceId: "b", unread: 2, hasMention: false },
    ]);
  });

  it("counts open tasks and adds one when there is another page", async () => {
    const api = fakeApi({
      "/workspaces/w/my-work/items": {
        items: [{ dueAt: null }, { dueAt: null }],
        hasNextPage: true,
      },
    });
    expect((await fetchMyWork(api, "w")).count).toBe(3);
  });

  it("counts conversations with unread messages and skips muted ones", async () => {
    const api = fakeApi({
      "/workspaces/w/chat/me/unread": {
        spaces: [
          { unreadCount: 3, muted: false },
          { unreadCount: 9, muted: true },
          { unreadCount: 0, muted: false },
          { unreadCount: 1 },
        ],
      },
    });
    expect(await fetchChatUnreadConversations(api, "w")).toBe(2);
  });

  it("lists spaces without archived ones", async () => {
    const api = fakeApi({
      "/workspaces/w/spaces": {
        items: [
          { id: "s1", name: "Kế toán" },
          { id: "s2", name: "Cũ", isArchived: true },
        ],
      },
    });
    expect(await fetchSpaces(api, "w")).toEqual([
      { id: "s1", name: "Kế toán" },
    ]);
  });

  it("builds a workspace's attention from Home's feed and its tasks", async () => {
    const api = fakeApi({
      "/workspaces/w/home/feed": {
        replies: [{ kind: "mention", actor: { name: "Lê Văn Bình" } }],
        summary: { approvalsPending: 2 },
      },
      "/workspaces/w/my-work/items": {
        items: [{ dueAt: new Date(2026, 9, 11).toISOString() }],
      },
    });
    expect(await fetchAttention(api, "w", new Date(2026, 9, 12, 10))).toEqual({
      overdue: 1,
      today: 0,
      approvals: 2,
      mentionedBy: "Lê Văn Bình",
    });
  });

  it("maps search results into work, docs and boards and encodes the text", async () => {
    const api = fakeApi({
      "/workspaces/w/command-search": {
        work: [
          {
            id: "i1",
            key: "KT-27",
            title: "Đối chiếu",
            boardId: "b1",
            boardName: "Đóng sổ",
          },
        ],
        docs: [{ id: "d1", title: "Quy trình", location: "Kế toán" }],
        boards: [{ id: "b1", name: "Đóng sổ", matchedItems: 2 }],
      },
    });
    const results = await searchWorkspace(api, "w", "đối chiếu & sao kê");
    expect(api.calls[0]).toBe(
      "/workspaces/w/command-search?q=%C4%91%E1%BB%91i%20chi%E1%BA%BFu%20%26%20sao%20k%C3%AA",
    );
    expect(results.work[0]).toMatchObject({
      title: "Đối chiếu",
      subtitle: "KT-27 · Đóng sổ",
      boardId: "b1",
    });
    expect(results.docs[0]).toMatchObject({
      title: "Quy trình",
      subtitle: "Kế toán",
    });
    expect(results.boards[0]).toMatchObject({ subtitle: "2 công việc khớp" });
  });

  it("lets a failed read reach the caller", async () => {
    await expect(
      fetchInboxSummary(fakeApi({ "/inbox/summary": new Error("offline") })),
    ).rejects.toThrow("offline");
  });
});
