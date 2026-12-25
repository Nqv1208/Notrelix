import { AxeBuilder } from "@axe-core/playwright";
import { expect, test, type Page } from "@playwright/test";
import { signInToConsole } from "./support/operator-console";
import {
  apiRead,
  apiWrite,
  findWorkspace,
  realUsers,
  signIn,
} from "./support/real-session";

test.setTimeout(180_000);

const idOf = (data: string | { id: string } | null) =>
  typeof data === "string" ? data : data!.id;

/** The number in the row of a reason on the operator's Automation screen; 0 when the reason is not listed. */
async function countOf(operator: Page, table: string, reason: string) {
  const row = operator
    .getByRole("table", { name: table })
    .getByRole("row")
    .filter({ hasText: reason });
  return (await row.count()) === 0
    ? 0
    : Number(await row.getByRole("cell").nth(1).innerText());
}

/** The runs that finished in the last day, from the sentence "2 of 14 runs failed (14%)." */
async function finishedRuns(operator: Page) {
  const failures = operator.getByRole("region", {
    name: "Failures in the last 24 hours",
  });
  await expect(failures).toContainText(/finished|failed/);
  return Number(/of (\d+) runs?/.exec(await failures.innerText())?.[1] ?? 0);
}

test("the operator sees a run finish and a rule stop, without any name of the tenant", async ({
  browser,
  page,
}) => {
  const unique = Date.now().toString(36);
  await signIn(page, realUsers.admin);
  const workspace = await findWorkspace(page, "Workspace 1");
  const root = `/workspaces/${workspace.id}`;
  const me = (await apiRead<{ userId: string }>(page, `${root}/members/me`))
    .userId;

  const operator = await (await browser.newContext()).newPage();
  try {
    await signInToConsole(operator);
    await operator.getByRole("link", { name: "Automation" }).click();
    const refresh = operator.getByRole("button", { name: "Refresh" });
    const finished = await finishedRuns(operator);
    const archived = await countOf(
      operator,
      "Stopped rules by reason",
      "Board was archived",
    );

    // A rule that fires on every new item, and one item.
    const board = idOf(
      (
        await apiWrite<string | { id: string }>(
          page,
          "POST",
          `${root}/boards`,
          { title: `Watched ${unique}`, visibility: "Workspace" },
        )
      ).data,
    );
    const ruleName = `Tell me ${unique}`;
    expect(
      (
        await apiWrite(page, "POST", `${root}/automations`, {
          name: ruleName,
          boardId: board,
          triggerEvent: "ItemCreated",
          actions: [
            {
              type: "NotifyMember",
              configuration: JSON.stringify({ userId: me }),
            },
          ],
        })
      ).status,
    ).toBe(201);
    const rule = (
      await apiRead<{ id: string; version: number }[]>(
        page,
        `${root}/automations?boardId=${board}`,
      )
    )[0]!;
    expect(
      (
        await apiWrite(
          page,
          "PATCH",
          `${root}/automations/${rule.id}/enabled`,
          {
            isEnabled: true,
            boardId: board,
            expectedVersion: rule.version,
          },
        )
      ).status,
    ).toBeLessThan(300);
    const { lists, version } = await apiRead<{
      lists: readonly { id: string }[];
      version: number;
    }>(page, `/boards/${board}/full`);
    expect(
      (
        await apiWrite(page, "POST", `/boards/${board}/items`, {
          groupId: lists[0]!.id,
          title: `Seen ${unique}`,
        })
      ).status,
    ).toBeLessThan(300);

    await expect(async () => {
      await refresh.click();
      expect(await finishedRuns(operator)).toBeGreaterThan(finished);
    }).toPass({ timeout: 60_000 });

    // Archiving the board stops its rule.
    expect(
      (
        await apiWrite(page, "POST", `/boards/${board}/archive`, {
          expectedVersion: version,
        })
      ).status,
    ).toBeLessThan(300);
    await expect(async () => {
      await refresh.click();
      expect(
        await countOf(
          operator,
          "Stopped rules by reason",
          "Board was archived",
        ),
      ).toBe(archived + 1);
    }).toPass({ timeout: 60_000 });

    const main = operator.locator("main");
    for (const name of [workspace.name, workspace.id, ruleName, rule.id])
      await expect(main).not.toContainText(name);
    const axe = await new AxeBuilder({ page: operator }).analyze();
    expect(
      axe.violations.filter((violation) =>
        ["serious", "critical"].includes(violation.impact ?? ""),
      ),
    ).toEqual([]);
  } finally {
    await operator.context().close();
  }

  const api = process.env.VITE_API_URL ?? "http://127.0.0.1:58000/api/v1";
  expect(
    (
      await page.request.get(
        `${new URL(api).origin}/operator/v1/automation/health`,
      )
    ).status(),
    "a workspace session is not an operator",
  ).toBe(401);
});
