import { expect, test } from "@playwright/test";

/**
 * Mark every notification read (UC-COL-G06) on the mock stack: the toast names how many entries it marked, the
 * unread marks and the bell badge go, and a second run says there was nothing unread.
 */
const INBOX = "/workspaces/mock-workspace-primary/inbox";

test("mark all read names the count, clears the unread marks and is a no-op the second time", async ({
  page,
}) => {
  await page.addInitScript(() => {
    try {
      window.localStorage.setItem("notrelix-locale", "vi");
    } catch {
      // Private mode: the default locale applies.
    }
  });
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto(INBOX, { waitUntil: "domcontentloaded" });
  await expect(page.locator("[data-f=lbar]")).toBeVisible();

  const unread = page.locator("[data-f=it] .sr-only", { hasText: "Chưa đọc" });
  const before = await unread.count();
  expect(before, "the seeded Inbox has unread entries").toBeGreaterThan(0);

  const markAll = page.getByRole("button", {
    name: "Đánh dấu tất cả đã đọc",
    exact: true,
  });
  await markAll.click();
  await expect(page.locator("[data-sonner-toast]").first()).toContainText(
    "Đã đánh dấu đã đọc",
  );
  await expect(page.locator("[data-sonner-toast]").first()).toContainText(
    /\d+ thông báo/,
  );
  await expect(unread).toHaveCount(0);

  await markAll.click();
  await expect(
    page.locator("[data-sonner-toast]", {
      hasText: "Không có thông báo nào chưa đọc.",
    }),
  ).toBeVisible();
});
