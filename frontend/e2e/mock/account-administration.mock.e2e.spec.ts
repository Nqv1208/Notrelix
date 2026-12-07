import { expect, test, type Page } from "@playwright/test";
import { MOCK_AUTH } from "../../packages/dev/mock-backend/src/state/mock-auth-directory";

/**
 * Account administration: invite and accept through the one-time link, change a role, remove a member, set
 * the default region, create a default route, then close the account (name + step-up) and reopen it.
 */
const scenario = process.env.VITE_MOCK_STATE ?? "default";
const admin = "/workspaces/mock-workspace-primary/admin";

test.beforeEach(async ({ page }) => {
  test.skip(scenario !== "default", "Assertions need the default world data");
  await page.addInitScript(() => {
    try {
      window.localStorage.setItem("notrelix-locale", "en");
    } catch {
      // Private mode: the default locale applies.
    }
  });
});

/** Answers the step-up with whichever factor the mock account has. */
async function prove(page: Page) {
  const code = page.getByLabel("Authenticator code");
  const password = page.getByLabel("Your password");
  await expect(code.or(password)).toBeVisible();
  if (await code.isVisible()) await code.fill(MOCK_AUTH.otpCode);
  else await password.fill(MOCK_AUTH.personalPassword);
}

/** The mock backend lives in the page: a full load would forget the invitation, so the link is opened by the router. */
async function openInApp(page: Page, link: string) {
  await page.evaluate((url) => {
    const { pathname, search } = new URL(url);
    window.history.pushState({}, "", `${pathname}${search}`);
    window.dispatchEvent(new PopStateEvent("popstate"));
  }, link);
}

test("invites a person, shows the link once and the accept page joins", async ({
  page,
  context,
}) => {
  await context.grantPermissions(["clipboard-read", "clipboard-write"]);
  await page.goto(`${admin}/members`);
  await page.getByRole("button", { name: "Invite someone" }).click();
  await page.getByLabel("Email").fill("new.person@example.com");
  await page.getByRole("button", { name: "Create invitation" }).click();
  await expect(page.getByText(/shown once/)).toBeVisible();
  const link = await page.getByLabel("Invitation link").inputValue();
  expect(link).toContain("/account-invitation?token=");
  await page.getByRole("button", { name: "Copy link" }).click();
  await expect(page.getByRole("button", { name: "Link copied" })).toBeVisible();
  await page.getByRole("button", { name: "Done" }).click();
  await expect(page.getByLabel("Invitation link")).toHaveCount(0);
  await expect(page.getByText("new.person@example.com")).toBeVisible();

  await openInApp(page, link);
  await expect(
    page.getByRole("heading", { name: "You are already in this account" }),
  ).toBeVisible();
  // The token is spent: opening the link again is one generic refusal.
  await openInApp(page, `${new URL(link).origin}${admin}/members`);
  await expect(
    page.getByRole("button", { name: "Invite someone" }),
  ).toBeVisible();
  await openInApp(page, link);
  await expect(
    page.getByRole("heading", { name: "This invitation is no longer valid" }),
  ).toBeVisible();
});

test("changes a member's role and removes a member after a confirmation", async ({
  page,
}) => {
  await page.goto(`${admin}/members`);
  const roles = page.getByRole("combobox", { name: /^Role of / });
  await expect(roles.nth(1)).toBeVisible();
  await roles.nth(1).selectOption("BillingAdmin");
  await expect(page.getByText(/is now Billing admin\./)).toBeVisible();
  await page
    .getByRole("button", { name: "Remove", exact: true })
    .first()
    .click();
  await expect(
    page.getByRole("group", { name: /^Remove .* from the account\?$/ }),
  ).toBeVisible();
  await page.getByRole("button", { name: "Remove member" }).click();
  await expect(page.getByText(/ was removed\./)).toBeVisible();
});

test("sets the default region after a confirmation that says new data only", async ({
  page,
}) => {
  await page.goto(`${admin}/region`);
  await page.getByLabel("Region").selectOption("SG");
  await page.getByRole("button", { name: "Review change" }).click();
  await expect(page.getByText(/Only new data uses Singapore/)).toBeVisible();
  await page.getByRole("button", { name: "Make default" }).click();
  await expect(
    page.getByText("Singapore is now the default region."),
  ).toBeVisible();
});

test("creates a default workspace route", async ({ page }) => {
  await page.goto(`${admin}/routes`);
  await page.getByRole("button", { name: "Add route" }).click();
  await page.getByLabel("Address").fill("e2e-route");
  await page.getByLabel("Also make it the default").check();
  await page.getByRole("button", { name: "Create route" }).click();
  await expect(page.getByText("Route e2e-route created.")).toBeVisible();
  const row = page.getByRole("listitem").filter({ hasText: "e2e-route" });
  await expect(row.getByText("Default", { exact: true }).first()).toBeVisible();
});

test("closes the account with its name and a proof, then reopens it", async ({
  page,
}) => {
  await page.goto(`${admin}/danger`);
  await page.getByRole("button", { name: "Close account" }).click();
  const panel = page.getByRole("group", { name: /^Close .*\?$/ });
  const title = (await panel.getAttribute("aria-label")) ?? "";
  const name = title.replace(/^Close /, "").replace(/\?$/, "");
  await panel.getByLabel("Account name").fill("Not the name");
  await prove(page);
  await panel.getByRole("button", { name: "Close account" }).click();
  await expect(page.getByText("That is not the account name.")).toBeVisible();
  await panel.getByLabel("Account name").fill(name);
  await prove(page);
  await panel.getByRole("button", { name: "Close account" }).click();
  await expect(page.getByText("This account is closed").first()).toBeVisible();
  await expect(page.getByText(/You can reopen it until/)).toBeVisible();

  await page.getByRole("button", { name: "Reopen account" }).click();
  await prove(page);
  await page
    .getByRole("group", { name: /^Reopen / })
    .getByRole("button", { name: "Reopen account" })
    .click();
  await expect(page.getByText("The account is open again.")).toBeVisible();
  await expect(
    page.getByRole("button", { name: "Close account" }),
  ).toBeVisible();
});
