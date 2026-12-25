import { expect, type Browser, type Page } from "@playwright/test";

const operatorUrl =
  process.env.REAL_E2E_OPERATOR_URL ?? "http://127.0.0.1:5180";
const operator = {
  email: process.env.REAL_E2E_OPERATOR_EMAIL ?? "operator@notrelix.test",
  password:
    process.env.REAL_E2E_OPERATOR_PASSWORD ?? "real-e2e-operator-password",
};

/** The operator console is a separate origin with its own sign-in; no tenant session is involved. */
export async function signInToConsole(page: Page) {
  await page.goto(operatorUrl);
  await page.getByLabel("Email").fill(operator.email);
  await page.getByLabel("Password").fill(operator.password);
  await page.getByRole("button", { name: "Sign in" }).click();
}

/** Signs in and opens a tenant; without one it opens the seeded one. */
export async function openTenantInConsole(
  page: Page,
  tenant?: { accountId: string },
) {
  await signInToConsole(page);
  if (tenant) {
    await expect(page.getByRole("button", { name: "Search" })).toBeVisible();
    await page.goto(`${operatorUrl}/#/tenants/${tenant.accountId}`);
    await expect(
      page.getByRole("heading", { name: "Plan", exact: true }),
    ).toBeVisible();
    return;
  }
  await page.getByLabel("Search tenants by name or slug").fill("notrelix");
  await page.getByRole("button", { name: "Search" }).click();
  await page.getByRole("link", { name: "Notrelix", exact: true }).click();
  await expect(page.getByRole("heading", { name: "Notrelix" })).toBeVisible();
}

/** An operator gives one Account its own limit for a capability, in a browser session of their own. */
export async function setAccountLimit(
  browser: Browser,
  accountId: string,
  feature: string,
  limit: number,
) {
  const context = await browser.newContext();
  try {
    const page = await context.newPage();
    await openTenantInConsole(page, { accountId });
    await page.getByLabel("Feature").selectOption(feature);
    await page.getByLabel("Limit", { exact: true }).fill(`${limit}`);
    await page
      .getByLabel("Reason (kept in the audit trail)")
      .fill("real e2e limit");
    await page.getByRole("button", { name: "Grant override" }).click();
    await expect(
      page.getByRole("cell", { name: feature, exact: true }),
    ).toBeVisible();
  } finally {
    await context.close();
  }
}

/** An operator moves one Account to a plan revision, named as the console lists it (for example "Pro r1"). */
export async function moveAccountToPlan(
  browser: Browser,
  accountId: string,
  revision: string,
) {
  const context = await browser.newContext();
  try {
    const page = await context.newPage();
    await openTenantInConsole(page, { accountId });
    await page
      .getByLabel("Move to plan revision")
      .selectOption({ label: revision });
    await page
      .getByRole("button", { name: "Change plan", exact: true })
      .click();
    const dialog = page.getByRole("dialog");
    await dialog.getByLabel(/Reason/).fill("real e2e plan change");
    await dialog.getByRole("button", { name: "Change plan" }).click();
    await expect(dialog).toBeHidden();
  } finally {
    await context.close();
  }
}
