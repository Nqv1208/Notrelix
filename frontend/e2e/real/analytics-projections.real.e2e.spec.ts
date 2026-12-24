import { AxeBuilder } from "@axe-core/playwright";
import { expect, test } from "@playwright/test";
import { signInToConsole } from "./support/operator-console";
import { apiRead, apiWrite, realUsers, signIn } from "./support/real-session";
import { createOwnedWorkspace } from "./support/real-workspace";

test.setTimeout(240_000);

/**
 * What a member does on a board reaches the Analytics copy of it through the message bus: a new and a
 * deleted item. The owner's comparison of the copy with the boards finds no difference, somebody outside the workspace
 * gets neither the comparison nor the operator view, and the operator sees the facts applied without any tenant name.
 */
interface Placements {
  readonly items: readonly {
    readonly itemId: string;
    readonly isArchived: boolean;
  }[];
}
interface Drift {
  readonly inSync: boolean;
  readonly projectedRows: number;
  readonly missing: number;
  readonly extra: number;
  readonly stale: number;
}
const idOf = (data: string | { id: string } | null) =>
  typeof data === "string" ? data : data!.id;

test("board changes reach the projection, the comparison is clean and the operator sees the facts applied", async ({
  browser,
  page,
}) => {
  await signIn(page, realUsers.admin);
  const workspace = await createOwnedWorkspace(page, "Projection health");
  const root = `/workspaces/${workspace.id}`;
  const board = idOf(
    (
      await apiWrite<string | { id: string }>(page, "POST", `${root}/boards`, {
        title: "Projected",
        visibility: "Workspace",
      })
    ).data,
  );
  const { lists } = await apiRead<{ lists: readonly { id: string }[] }>(
    page,
    `/boards/${board}/full`,
  );
  const add = async (title: string) => {
    const made = await apiWrite<{ id: string }>(
      page,
      "POST",
      `/boards/${board}/items`,
      { groupId: lists[0]!.id, title },
    );
    expect(made.status, title).toBeLessThan(300);
    return made.data!.id;
  };
  const kept = await add("Kept");
  const deleted = await add("Deleted");

  const projected = async () =>
    (await apiRead<Placements>(page, `${root}/work-placements`)).items
      .map((item) => item.itemId)
      .sort();
  await expect
    .poll(projected, { timeout: 60_000 })
    .toEqual([kept, deleted].sort());

  expect(
    (await apiWrite(page, "DELETE", `/board-items/${deleted}`)).status,
  ).toBeLessThan(300);
  await expect.poll(projected, { timeout: 60_000 }).toEqual([kept]);

  expect(
    await apiRead<Drift>(page, `${root}/work-placements/drift`),
  ).toMatchObject({
    inSync: true,
    projectedRows: 1,
    missing: 0,
    extra: 0,
    stale: 0,
  });

  const api = process.env.VITE_API_URL ?? "http://127.0.0.1:58000/api/v1";
  const operatorView = `${new URL(api).origin}/operator/v1/analytics/projections`;
  expect(
    (await page.request.get(operatorView)).status(),
    "a workspace session is not an operator",
  ).toBe(401);

  const outsider = await (await browser.newContext()).newPage();
  const operator = await (await browser.newContext()).newPage();
  try {
    await signIn(outsider, realUsers.guest);
    expect(
      (
        await outsider.request.get(`${api}${root}/work-placements/drift`)
      ).status(),
      "somebody outside the workspace",
    ).toBe(404);

    await signInToConsole(operator);
    await operator.getByRole("link", { name: "Projections" }).click();
    const facts = operator.getByRole("table", {
      name: "Facts of Work item placements",
    });
    for (const fact of [
      "board.item.created",
      "work-management.board-item-deleted",
    ]) {
      const cells = facts.getByRole("row").filter({ hasText: fact });
      await expect(async () => {
        await operator.getByRole("button", { name: "Refresh" }).click();
        await expect(cells.getByRole("cell").nth(1)).toHaveText("0");
        await expect(cells.getByRole("cell").nth(2)).toHaveText("0");
        await expect(cells.getByRole("cell").nth(6)).not.toBeEmpty();
      }).toPass({ timeout: 60_000 });
    }
    await expect(operator.locator("main")).not.toContainText(workspace.name);
    const axe = await new AxeBuilder({ page: operator }).analyze();
    expect(
      axe.violations.filter((violation) =>
        ["serious", "critical"].includes(violation.impact ?? ""),
      ),
    ).toEqual([]);
  } finally {
    await outsider.context().close();
    await operator.context().close();
  }
});
