import { describe, expect, it } from "vitest";
import { createNotrelixClient } from "@notrelix/contracts";
import {
  createWorkReportApi,
  type WorkReportApiClient,
} from "../../../../../apps/web/src/routes/workspaces/$workspaceId/reports/work-report-api";
import { defaultConfig, type MockPersona } from "../config/mock-config";
import { MockStore } from "../state/mock-store";
import { mockIds } from "../state/mock-ids";
import { createMockFetch } from "../transport/create-mock-fetch";

const workspaceId = mockIds.workspaces.primary;

function setup(persona: MockPersona = "owner") {
  const store = new MockStore({ ...defaultConfig, persona });
  const client = createNotrelixClient({
    baseUrl: "http://localhost:8000/api/v1",
    fetchImpl: createMockFetch(store),
  });
  return {
    store,
    api: createWorkReportApi(client.api as unknown as WorkReportApiClient),
  };
}

const PRIVATE_SPACE = "00000000-0000-7000-8000-00000000fff1";

/** A page of someone else's Private Space, written and commented on this week. */
function privatePage(store: MockStore) {
  const made = store.spaces.create(
    workspaceId,
    { userId: "someone-else", workspaceRole: "owner" },
    {
      id: PRIVATE_SPACE,
      name: "Finance",
      type: "Department",
      visibility: "Private",
      description: null,
      parentId: null,
      previousSiblingId: null,
      nextSiblingId: null,
      now: store.getClock().isoNow(),
    },
  );
  expect(made).toEqual({ kind: "ok" });
  const page = store.createPage(workspaceId, {
    title: "Private",
    spaceId: PRIVATE_SPACE,
  });
  for (let n = 0; n < 10; n += 1)
    store.docsHistory.addVersion(page.id, { userId: null, kind: "automatic" });
  store.createPageComment(page.id, store.getCurrentUser().id, "secret");
}

describe("activity reports in the mock world", () => {
  it("counts the pages created and edited, a page once a week however often it was edited", async () => {
    const { api, store } = setup();
    const created = (weeks: { created: number }[]) =>
      weeks.reduce((sum, week) => sum + week.created, 0);
    const before = await api.documentsActivity(workspaceId, 26);
    privatePage(store);
    const after = await api.documentsActivity(workspaceId, 26);

    expect(after.perWeek).toHaveLength(26);
    expect(after.pageCount).toBe(before.pageCount + 1);
    // Over the whole period: the mock dates a new page some days back, one for each page there already is.
    expect(created(after.perWeek)).toBe(created(before.perWeek) + 1);
    expect(after.perWeek.at(-1)?.edited).toBe(
      (before.perWeek.at(-1)?.edited ?? 0) + 1,
    );
  });

  it("does not count activity on a page the member cannot read", async () => {
    const { api, store } = setup("member");
    const documents = await api.documentsActivity(workspaceId, 4);
    const collaboration = await api.collaborationActivity(workspaceId, 4);
    privatePage(store);

    expect(await api.documentsActivity(workspaceId, 4)).toEqual(documents);
    expect(await api.collaborationActivity(workspaceId, 4)).toEqual(
      collaboration,
    );
  });

  it("counts comments and the people they mention, and drops a deleted comment", async () => {
    const { api, store } = setup();
    const before = await api.collaborationActivity(workspaceId, 2);
    const list = store.getLists(mockIds.boards.erp)[0];
    const card = store.getCards(list?.id ?? "").find((c) => !c.isArchived);
    const me = store.getCurrentUser().id;
    const comment = store.createCardComment(
      card?.id ?? "",
      me,
      "hello",
      undefined,
      [me, "someone-else"],
    );

    const after = await api.collaborationActivity(workspaceId, 2);
    expect(after.perWeek.at(-1)).toMatchObject({
      comments: (before.perWeek.at(-1)?.comments ?? 0) + 1,
      mentions: (before.perWeek.at(-1)?.mentions ?? 0) + 2,
    });
    expect(JSON.stringify(after)).not.toContain("hello");

    store.deleteCardComment(comment.id);
    expect(
      (await api.collaborationActivity(workspaceId, 2)).perWeek.at(-1)
        ?.comments,
    ).toBe(before.perWeek.at(-1)?.comments);
  });

  it("reports each connection's syncs and its last success, with no count for a calendar, admin only", async () => {
    const { api, store } = setup();
    const now = store.getClock().now().getTime();
    const twoDaysAgo = new Date(now - 2 * 86_400_000 - 60_000).toISOString();
    const at = store.getClock().isoNow();
    const url = "https://hooks.example.test/secret";
    const webhook = store.integrations.add("webhook", "u", at, url);
    webhook.status = "error";
    webhook.lastSuccessAt = twoDaysAgo;
    store.integrations.logTestDelivery(webhook.id, at);
    const calendar = store.integrations.add("google-calendar", "u", at, null);

    const all = await api.integrationSync(workspaceId, 8);
    expect(all.find((c) => c.connectionId === webhook.id)).toEqual({
      connectionId: webhook.id,
      provider: "webhook",
      syncHealth: "failed",
      syncs: 1,
      failures: 0,
      lastSuccessAt: twoDaysAgo,
      daysSinceLastSuccess: 2,
    });
    expect(JSON.stringify(all)).not.toContain("hooks.example.test");
    expect(
      await api.integrationSync(workspaceId, 8, calendar.id),
    ).toMatchObject([
      { syncs: null, failures: null, daysSinceLastSuccess: null },
    ]);
    await expect(
      setup("member").api.integrationSync(workspaceId, 8),
    ).rejects.toMatchObject({ status: 403 });
  });

  it("refuses a period outside one to twenty-six weeks", async () => {
    const { api } = setup();
    for (const weeks of [0, 27]) {
      await expect(
        api.documentsActivity(workspaceId, weeks),
      ).rejects.toMatchObject({ status: 422 });
      await expect(
        api.collaborationActivity(workspaceId, weeks),
      ).rejects.toMatchObject({ status: 422 });
      await expect(
        api.integrationSync(workspaceId, weeks),
      ).rejects.toMatchObject({ status: 422 });
    }
  });
});
