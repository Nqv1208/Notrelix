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
  it("lists the released Metrics, one per dashboard widget kind", async () => {
    const { status, body } = await list();
    expect(status).toBe(200);
    expect(body.metrics.map((m) => m.id)).toEqual([
      "completed-vs-created",
      "items-by-status",
      "open-items-per-assignee",
      "overdue-items",
    ]);
  });

  it("narrows by a search text", async () => {
    const { body } = await list("owner", "?search=overdue");
    expect(body.metrics.map((m) => m.id)).toContain("overdue-items");
    expect(body.metrics.map((m) => m.id)).not.toContain("items-by-status");
  });
});
