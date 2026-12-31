import { expect, test } from "@playwright/test";
import {
  apiRead,
  apiWrite,
  findWorkspace,
  realUsers,
  signIn,
} from "./support/real-session";

// Needs the collab sidecar: REAL_E2E_COLLAB=1 pnpm e2e:real live-editing
test.skip(
  process.env.REAL_E2E_COLLAB !== "1",
  "live editing runs with REAL_E2E_COLLAB=1",
);
test.use({ viewport: { width: 1440, height: 900 } });
test.setTimeout(240_000);

const editorName = /Type \/ to insert a block/;

test("two people write one page at once: both keep their words, see each other's name, and the stored page follows", async ({
  browser,
  page,
}) => {
  await signIn(page, realUsers.workspaceOwner);
  const workspace = await findWorkspace(page, "Workspace 3");
  const created = await apiWrite<string>(
    page,
    "POST",
    `/workspaces/${workspace.id}/pages`,
    { title: `Live ${Date.now()}` },
  );
  expect(created.status).toBe(201);
  const docId = created.data as string;
  const url = `/workspaces/${workspace.id}/docs/${docId}`;

  await page.goto(url);
  const mine = page.getByRole("textbox", { name: editorName });
  await mine.click();
  await page.keyboard.type("Alpha");

  const otherContext = await browser.newContext({
    viewport: { width: 1440, height: 900 },
  });
  const other = await otherContext.newPage();
  await signIn(other, realUsers.admin);
  await apiWrite(
    page,
    "POST",
    `/resources/documents.page/${docId}/permissions`,
    {
      subjectType: "User",
      subjectId: (await apiRead<{ id: string }>(other, "/auth/me")).id,
      level: "Editor",
    },
  );
  await other.goto(url);
  const theirs = other.getByRole("textbox", { name: editorName });
  await expect(theirs).toContainText("Alpha");

  await theirs.click();
  await other.keyboard.press("End");
  await other.keyboard.type(" Bravo");
  await expect(mine).toContainText("Alpha Bravo");
  // The other person's caret carries their name, not only a colour.
  await expect(mine.locator("span.border-x")).toContainText(/\S/);

  // One goes offline, both keep writing, nothing is lost.
  await otherContext.setOffline(true);
  await mine.click();
  await page.keyboard.press("Home");
  await page.keyboard.type("One ");
  await theirs.click();
  await other.keyboard.press("End");
  await other.keyboard.type(" Two");
  await otherContext.setOffline(false);
  await expect(mine).toContainText("One Alpha Bravo Two", { timeout: 30_000 });
  await expect(theirs).toContainText("One Alpha Bravo Two", {
    timeout: 30_000,
  });

  // The block rows, which search, versions and export read, show the same words.
  await expect
    .poll(
      async () =>
        JSON.stringify(await apiRead(page, `/pages/${docId}/blocks`)),
      { timeout: 30_000 },
    )
    .toContain("One Alpha Bravo Two");
  await otherContext.close();
});
