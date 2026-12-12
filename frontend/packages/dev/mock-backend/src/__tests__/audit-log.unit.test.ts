import { describe, expect, it } from "vitest";
import { defaultConfig, type MockPersona } from "../config/mock-config";
import { MockStore } from "../state/mock-store";
import { mockIds } from "../state/mock-ids";
import { createMockFetch } from "../transport/create-mock-fetch";

const workspaceId = mockIds.workspaces.primary;

async function call(persona: MockPersona, path: string) {
  const store = new MockStore({ ...defaultConfig, persona });
  const fetchImpl = createMockFetch(store);
  const response = await fetchImpl(
    `http://localhost:8000/api/v1/workspaces/${workspaceId}${path}`,
  );
  return response;
}

describe("the workspace audit log in the mock world", () => {
  it("pages rows newest first and honours the person filter", async () => {
    const first = await call("owner", "/audit-logs?limit=10");
    expect(first.status).toBe(200);
    const page = (await first.json()) as {
      items: { occurredAt: string; actorUserId: string | null }[];
      nextCursor: string | null;
    };
    expect(page.items).toHaveLength(10);
    expect(page.nextCursor).toBe("10");
    const times = page.items.map((row) => Date.parse(row.occurredAt));
    expect([...times].sort((a, b) => b - a)).toEqual(times);

    const actor = page.items.find((row) => row.actorUserId)!.actorUserId!;
    const filtered = (await (
      await call("owner", `/audit-logs?limit=200&actorUserId=${actor}`)
    ).json()) as { items: { actorUserId: string }[] };
    expect(filtered.items.length).toBeGreaterThan(0);
    expect(filtered.items.every((row) => row.actorUserId === actor)).toBe(true);
  });

  it("lets only the Owner export, as a CSV", async () => {
    const owner = await call("owner", "/audit-logs/export");
    expect(owner.status).toBe(200);
    expect(owner.headers.get("content-type")).toContain("text/csv");
    expect((await owner.text()).split("\r\n")[0]).toContain("occurred_at");
  });

  it("refuses a member who is not Owner or Admin", async () => {
    expect((await call("viewer", "/audit-logs")).status).toBe(403);
    expect((await call("viewer", "/audit-logs/export")).status).toBe(403);
  });
});
