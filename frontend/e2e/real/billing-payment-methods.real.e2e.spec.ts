import { execFileSync } from "node:child_process";
import { expect, test } from "@playwright/test";
import {
  apiRead,
  apiWrite,
  findWorkspace,
  realUsers,
  signIn,
} from "./support/real-session";

/**
 * The cards on file on the real backend. The stack has no payment provider key, so the provider's hosted page cannot be
 * reached: the cards are put in the database the way a confirmed setup leaves them, and what is proven here is the page, the
 * rules that need no provider, and that a provider step that cannot run changes nothing.
 */
function sql(statement: string): string {
  return execFileSync("docker", [
    "exec",
    "notrelix-fe-real-e2e-postgres",
    "psql",
    "-U",
    "postgres",
    "-d",
    "notrelix_real_e2e",
    "-tA",
    "-c",
    statement,
  ])
    .toString()
    .trim();
}

test.use({ viewport: { width: 1440, height: 900 } });
test.setTimeout(120_000);

interface Cards {
  readonly canManage: boolean;
  readonly items: readonly { id: string; last4: string; isDefault: boolean }[];
}

test("the owner sees the cards on file, keeps the only card of a paid plan, and a provider that is not set up changes nothing", async ({
  page,
}) => {
  await signIn(page, realUsers.admin);
  const workspace = await findWorkspace(page, "Workspace 1");
  const account = sql(
    `select account_id from workspace.workspaces where id = '${workspace.id}'`,
  );
  const clean = () =>
    sql(`delete from billing.payment_methods where account_id = '${account}'`);
  const card = (last4: string, isDefault: boolean, expiry: string) =>
    sql(
      `insert into billing.payment_methods (id, account_id, workspace_id, provider, provider_method_id, last4, brand,
         expiry_month, expiry_year, status, is_default, created_at, version)
       select gen_random_uuid(), '${account}', '${workspace.id}', 'Stripe', 'pm_e2e_${last4}', '${last4}', 'visa',
         extract(month from ${expiry})::int, extract(year from ${expiry})::int, 'Active', ${isDefault}, now(), 1`,
    );
  clean();
  sql(
    `insert into billing.billing_customers (id, account_id, provider_customer_id, status, created_at, version)
     select gen_random_uuid(), '${account}', 'cus_e2e', 'Active', now(), 1
     where not exists (select 1 from billing.billing_customers where account_id = '${account}')`,
  );
  const cards = () =>
    apiRead<Cards>(page, `/workspaces/${workspace.id}/billing/payment-methods`);

  try {
    await page.goto(`/workspaces/${workspace.id}/billing`);
    const box = page.getByRole("region", { name: "Payment method" });
    await expect(box.getByText("No card on file.")).toBeVisible();
    await box.getByRole("button", { name: "Add a payment method" }).click();
    await expect(box.getByRole("alert")).toHaveText(
      "Payments are not set up for this environment.",
    );
    expect((await cards()).items).toHaveLength(0);

    // The card expires next month: the page warns, and the only card of a paid plan stays.
    card("4821", true, "(now() + interval '1 month')");
    await page.reload();
    await expect(
      box.getByText("Visa •••• 4821", { exact: true }),
    ).toBeVisible();
    await expect(box.getByText("Default", { exact: true })).toBeVisible();
    await expect(box.getByRole("status")).toContainText(
      "Visa •••• 4821 expires",
    );
    await box.getByRole("button", { name: "Remove: Visa •••• 4821" }).click();
    await box.getByRole("button", { name: "Remove card" }).click();
    await expect(box.getByRole("alert")).toHaveText(
      "The only card of a paid plan cannot be removed. Add another card first.",
    );

    // A second card: neither making it the default nor removing it can reach a provider, so both are refused and undone.
    card("4444", false, "(now() + interval '2 years')");
    await page.reload();
    await box
      .getByRole("button", { name: "Set as default: Visa •••• 4444" })
      .click();
    await expect(box.getByRole("alert")).toHaveText(
      "Payments are not set up for this environment.",
    );
    await box.getByRole("button", { name: "Remove: Visa •••• 4444" }).click();
    await box.getByRole("button", { name: "Remove card" }).click();
    await expect(box.getByRole("alert")).toHaveText(
      "Payments are not set up for this environment.",
    );
    const after = await cards();
    expect(after.canManage).toBe(true);
    expect(after.items.map((c) => [c.last4, c.isDefault])).toEqual([
      ["4821", true],
      ["4444", false],
    ]);
  } finally {
    clean();
  }
});

test("a workspace admin neither reads nor changes the cards on file", async ({
  page,
}) => {
  await signIn(page, realUsers.workspaceAdmin);
  const workspace = await findWorkspace(page, "Workspace 3");
  const cards = `/workspaces/${workspace.id}/billing/payment-methods`;

  const attempts = [
    await apiWrite(page, "POST", `${cards}/setups`),
    await apiWrite(page, "POST", `${cards}/setups/confirm`, {
      setupId: "cs_test_e2e",
    }),
    await apiWrite(page, "PUT", `${cards}/${crypto.randomUUID()}/default`, {}),
    await apiWrite(page, "DELETE", `${cards}/${crypto.randomUUID()}`),
  ];
  expect(attempts.map((a) => a.status)).toEqual([403, 403, 403, 403]);

  await page.goto(`/workspaces/${workspace.id}/billing`);
  await expect(
    page.getByRole("heading", {
      name: "Only the account owner can see billing",
    }),
  ).toBeVisible();
  await expect(
    page.getByRole("region", { name: "Payment method" }),
  ).toHaveCount(0);
});
