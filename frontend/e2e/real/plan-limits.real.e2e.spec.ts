import { expect, test, type Browser, type Page } from "@playwright/test";
import { freshMember } from "./support/fresh-person";
import { grantOverride, openTenantInConsole } from "./support/operator-console";
import { apiRead, apiWrite } from "./support/real-session";
import { storeBytesInDatabase } from "./support/stored-bytes";

/**
 * What a plan stops and what it leaves alone (UC-BIL-F03, UC-BIL-I03): a file the plan has no storage for is refused with
 * the person who can change that, everything stored stays usable, and a limit that shrinks below what is in use
 * takes nothing away. Each test makes its own account on the Free plan.
 */
test.setTimeout(240_000);
test.use({ viewport: { width: 1440, height: 900 }, actionTimeout: 30_000 });

const FREE_PLAN_BYTES = 2 * 1024 ** 3;

interface FullBoard {
  readonly lists: readonly { readonly id: string }[];
}

interface FileRow {
  readonly id: string;
  readonly filename: string;
}

const idOf = (data: string | { id: string } | null) =>
  typeof data === "string" ? data : data!.id;

/** A new account's own workspace with one board, and the groups of that board. */
async function newBoard(page: Page, label: string) {
  const { workspaceId } = await freshMember(page, label);
  const { accountId } = await apiRead<{ accountId: string }>(
    page,
    "/auth/bootstrap",
  );
  const made = await apiWrite<string | { id: string }>(
    page,
    "POST",
    `/workspaces/${workspaceId}/boards`,
    { title: `Limits ${Date.now().toString(36)}`, visibility: "Workspace" },
  );
  expect(made.status, "create the board").toBeLessThan(300);
  const boardId = idOf(made.data);
  const { lists } = await apiRead<FullBoard>(page, `/boards/${boardId}/full`);
  return { workspaceId, accountId, boardId, groups: lists.map((l) => l.id) };
}

/** The operator gives the account its own limit for one capability. */
async function setLimit(
  browser: Browser,
  accountId: string,
  feature: string,
  limit: number,
) {
  const context = await browser.newContext();
  try {
    const operatorPage = await context.newPage();
    await openTenantInConsole(operatorPage, { accountId });
    await grantOverride(operatorPage, feature, limit, "real e2e plan limits");
  } finally {
    await context.close();
  }
}

test("a file the plan has no storage for is refused and names who can change it, the stored files stay usable, and Retry stores it once there is room", async ({
  browser,
  page,
}) => {
  const { workspaceId, accountId, boardId, groups } = await newBoard(
    page,
    "storage",
  );
  const item = await apiWrite<string | { id: string }>(
    page,
    "POST",
    `/boards/${boardId}/items`,
    { groupId: groups[0], title: "Holds files" },
  );
  const itemId = idOf(item.data);
  const files = () =>
    apiRead<FileRow[]>(page, `/board-items/${itemId}/attachments`);
  const attach = async (name: string) => {
    await page.getByRole("button", { name: "Add an attachment" }).click();
    await page
      .locator("input[type=file]")
      .first()
      .setInputFiles({
        name,
        mimeType: "text/plain",
        buffer: Buffer.from(name),
      });
  };

  await page.goto(
    `/workspaces/${workspaceId}/boards/${boardId}?item=${itemId}`,
  );
  await attach("first.txt");
  await expect
    .poll(async () => (await files()).map((f) => f.filename))
    .toEqual(["first.txt"]);

  // The account's plan is full. Nothing that is stored changes.
  storeBytesInDatabase(accountId, workspaceId, FREE_PLAN_BYTES);
  await page.reload();
  await attach("second.txt");
  const refusal = page.getByText(
    /not enough storage left in this account's plan\. An account owner can upgrade it/,
  );
  await expect(refusal.first()).toBeVisible();
  const stored = await files();
  expect(stored.map((f) => f.filename)).toEqual(["first.txt"]);
  const content = await page.request.get(
    `${process.env.VITE_API_URL ?? "http://127.0.0.1:58000/api/v1"}/board-items/${itemId}/attachments/${stored[0]!.id}/content`,
  );
  expect(content.status(), "a stored file still opens").toBe(200);

  // Room again: the same row goes through on Retry.
  await setLimit(browser, accountId, "STORAGE_GB", 3);
  await page.getByRole("button", { name: "Retry" }).first().click();
  await expect
    .poll(async () => (await files()).map((f) => f.filename).sort())
    .toEqual(["first.txt", "second.txt"]);
  await expect(refusal).toHaveCount(0);

  // Over the limit once more: deleting still works.
  storeBytesInDatabase(accountId, workspaceId, FREE_PLAN_BYTES);
  const removed = await apiWrite(
    page,
    "DELETE",
    `/board-items/${itemId}/attachments/${stored[0]!.id}`,
  );
  expect(removed.status, "a file is deleted while over").toBeLessThan(300);
  expect((await files()).map((f) => f.filename)).toEqual(["second.txt"]);
});

test("a limit that shrinks below what is in use keeps every rule on and refuses only the next one", async ({
  browser,
  page,
}) => {
  const { workspaceId, accountId, boardId, groups } = await newBoard(
    page,
    "shrink",
  );
  const rules = `/workspaces/${workspaceId}/automations`;
  const ruleOn = async (name: string) => {
    const made = await apiWrite<string>(page, "POST", rules, {
      name,
      boardId,
      triggerEvent: "ItemCreated",
      triggerConfiguration: "{}",
      actions: [
        {
          type: "MoveItem",
          configuration: JSON.stringify({ targetGroupId: groups[1] }),
        },
      ],
    });
    expect(made.status, `create ${name}`).toBeLessThan(300);
    return {
      id: made.data as string,
      answer: await apiWrite<{ planReason?: string; ruleCode?: string }>(
        page,
        "PATCH",
        `${rules}/${made.data}/enabled`,
        { isEnabled: true, boardId },
      ),
    };
  };
  const enabled = async () =>
    (
      await apiRead<{ name: string; isEnabled: boolean }[]>(
        page,
        `${rules}?boardId=${boardId}`,
      )
    )
      .filter((rule) => rule.isEnabled)
      .map((rule) => rule.name)
      .sort();

  const first = await ruleOn("One");
  expect(first.answer.status, "the first rule").toBeLessThan(300);
  expect((await ruleOn("Two")).answer.status, "the second").toBeLessThan(300);

  await setLimit(browser, accountId, "AUTOMATION_RULE", 1);

  const third = await ruleOn("Three");
  expect(third.answer.status, "the third rule").toBe(400);
  expect(third.answer.data).toMatchObject({
    ruleCode: "Billing_Usage_FeatureLimitExceeded",
    planReason: "limit_reached",
  });
  expect(await enabled()).toEqual(["One", "Two"]);

  // What is over the limit can always be turned off.
  const off = await apiWrite(page, "PATCH", `${rules}/${first.id}/enabled`, {
    isEnabled: false,
    boardId,
  });
  expect(off.status, "turn a rule off").toBeLessThan(300);
  expect(await enabled()).toEqual(["Two"]);
});
