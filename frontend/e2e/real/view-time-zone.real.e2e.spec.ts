import { expect, test } from "@playwright/test";
import { apiRead, apiWrite, realUsers, signIn } from "./support/real-session";
import { createOwnedWorkspace } from "./support/real-workspace";

// The browser is a day ahead of the workspace for most of the day: a day read in the browser's zone is the wrong one.
test.use({
  viewport: { width: 1440, height: 900 },
  timezoneId: "Pacific/Kiritimati",
});
test.setTimeout(150_000);

/**
 * With the workspace in America/New_York (UTC-4 in June) and the browser in Pacific/Kiritimati (UTC+14):
 * a day picked in a Date field stays that day, and a due at 21:00 on 10 June in New York, which is 11 June in UTC and in
 * the browser, is found on 10 June, the workspace's day, for everyone.
 */
interface FullBoard {
  readonly lists: readonly { readonly id: string }[];
  readonly columns: readonly {
    readonly id: string;
    readonly fieldType: string;
    readonly isSystem: boolean;
  }[];
}

test("a date filter keeps a picked day in every zone and finds a due on the workspace's day", async ({
  page,
}) => {
  await signIn(page, realUsers.admin);
  const workspace = await createOwnedWorkspace(page, "Time zone");
  // The workspace's own defaults form, as its owner uses it.
  await page.goto(`/workspaces/${workspace.id}/settings`);
  await page.getByLabel("Time zone", { exact: true }).fill("America/New_York");
  const saved = page.waitForResponse(
    (response) =>
      response.request().method() === "PUT" &&
      response.url().endsWith(`/workspaces/${workspace.id}/settings`),
  );
  await page
    .getByRole("form", { name: "Defaults" })
    .getByRole("button", { name: "Save changes" })
    .click();
  expect((await saved).status(), "set the workspace time zone").toBeLessThan(
    300,
  );

  const created = await apiWrite<string>(
    page,
    "POST",
    `/workspaces/${workspace.id}/boards`,
    { title: `Zone ${Date.now().toString(36)}`, visibility: "Workspace" },
  );
  const boardId = created.data as unknown as string | { id: string };
  const id = typeof boardId === "string" ? boardId : boardId.id;
  const field = await apiWrite<string | { id: string }>(
    page,
    "POST",
    `/boards/${id}/fields`,
    { name: "Go live", type: "date" },
  );
  const fieldId = typeof field.data === "string" ? field.data : field.data!.id;
  const full = await apiRead<FullBoard>(page, `/boards/${id}/full`);
  const dueFieldId = full.columns.find(
    (column) => column.isSystem && column.fieldType.toLowerCase() === "date",
  )!.id;
  const groupId = full.lists[0]!.id;
  const item = async (title: string, dueDate?: string) => {
    const created = await apiWrite<{ id: string }>(
      page,
      "POST",
      `/boards/${id}/items`,
      { groupId, title, ...(dueDate ? { dueDate } : {}) },
    );
    expect(created.status, `create ${title}`).toBeLessThan(300);
    return created.data!.id;
  };
  await item("Due in the evening", "2026-06-11T01:00:00Z");
  const picked = await item("Goes live on the 10th");
  const { version } = await apiRead<{ version: number }>(
    page,
    `/board-items/${picked}`,
  );
  const dated = await apiWrite(
    page,
    "PATCH",
    `/board-items/${picked}/values/${fieldId}`,
    { value: "2026-06-10T00:00:00.000Z", expectedVersion: version },
  );
  expect(dated.status, "date the item").toBeLessThan(300);

  const rows = page.locator("[data-row-id]");
  const on = async (filterField: string, day: string) => {
    await page.goto(
      `/workspaces/${workspace.id}/boards/${id}?view=table&filter=${encodeURIComponent(`c2:and~${filterField}.equals.${day}`)}`,
    );
    await expect(page.getByRole("tab", { name: /Table/ })).toBeVisible();
  };
  await on(fieldId, "2026-06-10");
  await expect(rows).toHaveCount(1);
  await expect(rows).toContainText("Goes live on the 10th");
  await on(dueFieldId, "2026-06-10");
  await expect(rows).toHaveCount(1);
  await expect(rows).toContainText("Due in the evening");
  for (const filterField of [fieldId, dueFieldId]) {
    await on(filterField, "2026-06-11");
    await expect(rows).toHaveCount(0);
  }
});
