import { expect, test, type Locator } from "@playwright/test";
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

/** The editor's words without the name labels of the others' cursors. */
const words = (editor: Locator) =>
  editor.evaluate((node) => {
    const copy = node.cloneNode(true) as HTMLElement;
    copy.querySelectorAll("span.border-x").forEach((caret) => caret.remove());
    return copy.textContent;
  });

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
  await expect(
    page.getByRole("status").filter({ hasText: /typing|đang nhập/ }),
  ).toBeVisible();
  await expect.poll(() => words(mine)).toContain("Alpha Bravo");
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
  for (const editor of [mine, theirs])
    await expect
      .poll(() => words(editor), { timeout: 30_000 })
      .toContain("One Alpha Bravo Two");

  // The block rows, which search, versions and export read, show the same words.
  await expect
    .poll(
      async () => JSON.stringify(await apiRead(page, `/pages/${docId}/blocks`)),
      { timeout: 30_000 },
    )
    .toContain("One Alpha Bravo Two");

  // A version restore under two open editors: both show the restored text once, and go on together.
  const kept = await apiWrite<{ id: string }>(
    page,
    "POST",
    `/pages/${docId}/versions`,
    { name: "Before the last words" },
  );
  expect(kept.status).toBe(201);
  await mine.click();
  await page.keyboard.press("End");
  await page.keyboard.type(" Later");
  const blocks = async () =>
    (
      await apiRead<{ items: { id: string; version: number }[] }>(
        page,
        `/pages/${docId}/blocks`,
      )
    ).items;
  await expect
    .poll(async () => JSON.stringify(await blocks()), { timeout: 30_000 })
    .toContain("Later");
  const restored = await apiWrite(
    page,
    "POST",
    `/pages/${docId}/versions/${kept.data?.id}/restore`,
    {
      currentBlocks: (await blocks()).map(({ id, version }) => ({
        blockId: id,
        version,
      })),
    },
  );
  expect(restored.status).toBe(200);
  for (const editor of [mine, theirs])
    await expect
      .poll(() => words(editor), { timeout: 60_000 })
      .toBe("One Alpha Bravo Two");
  await theirs.click();
  await other.keyboard.press("End");
  await other.keyboard.type(" Again");
  for (const editor of [mine, theirs])
    await expect
      .poll(() => words(editor), { timeout: 30_000 })
      .toBe("One Alpha Bravo Two Again");
  await otherContext.close();
});
