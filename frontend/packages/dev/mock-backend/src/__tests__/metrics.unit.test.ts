import { describe, expect, it } from "vitest";
import { defaultConfig, type MockPersona } from "../config/mock-config";
import { MockStore } from "../state/mock-store";
import { mockIds } from "../state/mock-ids";
import { createMockFetch } from "../transport/create-mock-fetch";

const workspaceId = mockIds.workspaces.primary;

async function list(persona: MockPersona = "owner", query = "") {
  const store = new MockStore({ ...defaultConfig, persona });
  const fetchImpl = createMockFetch(store);
  const response = await fetchImpl(
    `http://localhost:8000/api/v1/workspaces/${workspaceId}/metrics${query}`,
  );
  return {
    status: response.status,
    body: (await response.json()) as { metrics: { id: string }[] },
  };
}

describe("metric catalog in the mock world", () => {
  it("lists the released Metrics, one per dashboard widget kind and the work item count", async () => {
    const { status, body } = await list();
    expect(status).toBe(200);
    expect(body.metrics.map((m) => m.id)).toEqual([
      "completed-vs-created",
      "items-by-status",
      "open-items-per-assignee",
      "overdue-items",
      "work-item-count",
    ]);
  });

  it("narrows by a search text", async () => {
    const { body } = await list("owner", "?search=overdue");
    expect(body.metrics.map((m) => m.id)).toContain("overdue-items");
    expect(body.metrics.map((m) => m.id)).not.toContain("items-by-status");
  });
});

describe("work item count in the mock world", () => {
  async function count(query = "") {
    const store = new MockStore({ ...defaultConfig, persona: "owner" });
    const fetchImpl = createMockFetch(store);
    const response = await fetchImpl(
      `http://localhost:8000/api/v1/workspaces/${workspaceId}/metrics/work-item-count${query}`,
    );
    return {
      status: response.status,
      body: (await response.json()) as {
        state: string;
        active: number | null;
        archived: number | null;
        rows: { boardId: string }[];
      },
    };
  }

  it("answers the figures with the archive views and a board grouping", async () => {
    const all = await count("?groupBy=board");
    expect(all.status).toBe(200);
    expect(all.body.state).toBe("Available");
    expect(all.body.rows.length).toBeGreaterThan(0);

    const active = await count("?archive=active");
    expect(active.body.archived).toBeNull();
    expect(active.body.active).toBe(all.body.active);
  });

  it("refuses an unknown archive state and a date range", async () => {
    expect((await count("?archive=sometimes")).status).toBe(422);
    expect((await count("?from=2026-01-01")).status).toBe(422);
  });
});
