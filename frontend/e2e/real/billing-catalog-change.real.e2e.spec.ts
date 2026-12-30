import { execFileSync } from "node:child_process";
import { expect, test } from "@playwright/test";
import { freshMember } from "./support/fresh-person";

/**
 * UC-BIL-W02: the plan catalog is the backend's. A name and a price changed in the database show on the plan page of the
 * running build, with no frontend release.
 */
test.use({ viewport: { width: 1440, height: 900 } });
test.setTimeout(120_000);

function setProPlan(name: string, price: number) {
  execFileSync("docker", [
    "exec",
    "notrelix-fe-real-e2e-postgres",
    "psql",
    "-U",
    "postgres",
    "-d",
    "notrelix_real_e2e",
    "-v",
    "ON_ERROR_STOP=1",
    "-c",
    `UPDATE billing.plans SET name = '${name}', price_amount = ${price} WHERE family_key = 'pro'`,
  ]);
}

test("a plan's name and price changed in the backend show on the plan page without a frontend release", async ({
  page,
}) => {
  const { workspaceId } = await freshMember(page, "catalog");
  await page.goto(`/workspaces/${workspaceId}/billing?view=compare`);
  const pro = page.getByRole("columnheader", { name: "Pro", exact: true });
  await expect(pro).toBeVisible();
  await expect(page.getByText(/89[.,]000/).first()).toBeVisible();

  try {
    setProPlan("Pro Plus", 99000);
    await page.reload();

    await expect(
      page.getByRole("columnheader", { name: "Pro Plus", exact: true }),
    ).toBeVisible();
    await expect(page.getByText(/99[.,]000/).first()).toBeVisible();
    await expect(page.getByText(/89[.,]000/)).toHaveCount(0);
  } finally {
    setProPlan("Pro", 89000);
  }
});
