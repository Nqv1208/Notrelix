import { expect, test, type Page } from "@playwright/test";
import { findWorkspace, realUsers, signIn } from "./support/real-session";

test.use({ viewport: { width: 1440, height: 900 } });

/** Console errors and page errors raised while a page is open. */
function watchErrors(page: Page): string[] {
  const errors: string[] = [];
  page.on("console", (message) => {
    if (message.type() === "error") errors.push(message.text());
  });
  page.on("pageerror", (error) => errors.push(error.message));
  return errors;
}

test("billing shows what the workspace's billing grants, with the seeded limit and use, and says the rest is not available yet", async ({
  page,
}) => {
  // Billing is read by account Owners and their delegates (owner decision 2026-12-29); this user owns the account.
  await signIn(page, realUsers.admin);
  const workspace = await findWorkspace(page, "Workspace 1");
  const errors = watchErrors(page);

  await page.goto(`/workspaces/${workspace.id}/billing`);

  await expect(
    page.getByRole("heading", { level: 2, name: "Plans and billing" }),
  ).toBeVisible();
  const row = page.getByRole("list", {
    name: "Capabilities granted by billing",
  });
  await expect(row.getByText("Automation rules")).toBeVisible();
  await expect(row.getByText(/^\d+ of 500 used$/)).toBeVisible();
  await expect(row.getByText("Member seats")).toBeVisible();
  await expect(row.getByText("Guest seats")).toBeVisible();
  await expect(row.getByText("Storage")).toBeVisible();
  await expect(page.getByText("Current plan")).toBeVisible();
  await expect(
    row.getByRole("meter", { name: "Automation rules" }),
  ).toBeVisible();
  await expect(page.getByText(/Seats are not bought/)).toBeVisible();
  expect(errors).toEqual([]);
});
