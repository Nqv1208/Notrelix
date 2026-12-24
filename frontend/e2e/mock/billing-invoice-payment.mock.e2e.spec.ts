import { expect, test } from "@playwright/test";

/**
 * Paying the overdue invoice of the `billing-past-due` world:
 * `VITE_MOCK_PERSONA=owner VITE_MOCK_STATE=billing-past-due pnpm e2e:mock billing-invoice-payment`.
 */
const scenario = process.env.VITE_MOCK_STATE ?? "default";
const invoices = "/workspaces/mock-workspace-primary/billing?view=invoices";

test.beforeEach(async ({ page }) => {
  test.skip(
    scenario !== "billing-past-due",
    "Assertions need the world with an overdue invoice",
  );
  await page.addInitScript(() => {
    try {
      window.localStorage.setItem("notrelix-locale", "vi");
    } catch {
      // Private mode: the default locale applies.
    }
  });
});

test("an overdue invoice is paid with the keyboard, waits for the provider, and only then reads as paid", async ({
  page,
}) => {
  await page.goto(invoices);
  const row = page
    .getByRole("table", { name: "Hoá đơn" })
    .getByRole("row")
    .filter({ hasText: "HĐ-2026-0131" });
  await expect(row).toContainText("Quá hạn");
  const pay = page.getByRole("button", { name: "Thanh toán ngay" });
  await pay.focus();
  await page.keyboard.press("Enter");
  await expect(
    page.getByRole("button", { name: "Đang gửi thanh toán…" }),
  ).toBeDisabled();
  await expect(row).not.toContainText("Đã thanh toán");
  await expect(row).toContainText("Đã thanh toán");
  await expect(pay).toHaveCount(0);
});

test("paying from the overview settles the overdue notice", async ({
  page,
}) => {
  await page.goto("/workspaces/mock-workspace-primary/billing");
  await page.getByRole("button", { name: "Thanh toán ngay" }).click();
  await expect(page.getByText(/HĐ-2026-0131/).first()).toBeVisible();
  await expect(
    page.getByRole("button", { name: "Thanh toán ngay" }),
  ).toHaveCount(0);
});
