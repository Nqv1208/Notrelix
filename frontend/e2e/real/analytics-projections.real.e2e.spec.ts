import { AxeBuilder } from "@axe-core/playwright";
import { expect, test } from "@playwright/test";
import { signInToConsole } from "./support/operator-console";
import {
  apiRead,
  apiWrite,
  findWorkspace,
  realUsers,
  signIn,
} from "./support/real-session";

test.setTimeout(240_000);

/**
 * The owner compares the Analytics copy of the boards with the boards and rebuilds it (the seeded items were written
 * without events, so on a fresh stack the comparison names them as missing). From then on a new and a deleted item reach
 * the copy through the message bus and the comparison stays clean. Somebody outside the workspace learns nothing, a
 * workspace session is no operator, and the operator sees the facts applied without any tenant name.
 */
interface Drift {
  readonly inSync: boolean;
  readonly sourceRows: number;
  readonly projectedRows: number;
  readonly missing: number;
  readonly extra: number;
  readonly stale: number;
  readonly settling: number;
  readonly rows: readonly { readonly kind: string }[];
}
const idOf = (data: string | { id: string } | null) =>
  typeof data === "string" ? data : data!.id;

test("a rebuild clears the differences, board changes reach the projection and the operator sees the facts applied", async ({
  browser,
  page,
}) => {
  await signIn(page, realUsers.admin);
  const workspace = await findWorkspace(page, "Workspace 1");
  const root = `/workspaces/${workspace.id}`;
  const drift = () => apiRead<Drift>(page, `${root}/work-placements/drift`);
  const equal = (rows: number) => ({
    inSync: true,
    sourceRows: rows,
    projectedRows: rows,
    missing: 0,
    extra: 0,
    stale: 0,
    settling: 0,
  });

  const before = await drift();
  expect(before.rows.length > 0, "a difference is named").toBe(!before.inSync);
  expect(
    (await apiWrite(page, "POST", `${root}/work-placements/rebuild`)).status,
  ).toBe(200);
  expect(await drift()).toMatchObject(equal(before.sourceRows));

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
    const made = await apiWrite<{ id: string; version: number }>(
      page,
      "POST",
      `/boards/${board}/items`,
      { groupId: lists[0]!.id, title },
    );
    expect(made.status, title).toBeLessThan(300);
    return made.data!;
  };
  await add("Kept");
  const deleted = await add("Deleted");
  await expect
    .poll(drift, { timeout: 60_000 })
    .toMatchObject(equal(before.sourceRows + 2));

  expect(
    (
      await apiWrite(
        page,
        "DELETE",
        `/board-items/${deleted.id}?expectedVersion=${deleted.version}`,
      )
    ).status,
  ).toBeLessThan(300);
  await expect
    .poll(drift, { timeout: 60_000 })
    .toMatchObject(equal(before.sourceRows + 1));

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
    const driftStatus = async (id: string) =>
      (
        await outsider.request.get(
          `${api}/workspaces/${id}/work-placements/drift`,
        )
      ).status();
    const refused = await driftStatus(workspace.id);
    expect([403, 404]).toContain(refused);
    expect(
      await driftStatus(crypto.randomUUID()),
      "an outsider cannot tell the workspace from a made-up one",
    ).toBe(refused);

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
    await expect(operator.locator("main")).not.toContainText(workspace.id);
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
