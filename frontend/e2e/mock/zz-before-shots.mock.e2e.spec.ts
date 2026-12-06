import { expect, test } from "@playwright/test";

const dir = process.env.WM_SHOTS_DIR ?? "";
const NOW = new Date("2026-10-12T10:40:00+07:00");
async function init(page: import("@playwright/test").Page) {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.clock.setFixedTime(NOW);
  await page.addInitScript(() => {
    window.localStorage.setItem("notrelix-locale", "vi");
    window.localStorage.setItem("notrelix-theme-mode", "light");
  });
}
test("inbox shots", async ({ page }) => {
  await init(page);
  await page.goto("/workspaces/mock-workspace-primary/inbox");
  await expect(page.locator("[data-f=lbar]")).toBeVisible();
  await page.waitForTimeout(500);
  const w = await page.evaluate(() => document.documentElement.scrollWidth);
  console.log("SCROLLWIDTH inbox", w);
  await page.screenshot({ path: `${dir}/inbox-list-390.png` });
  await page.getByRole("tab", { name: /Nhắc tên/ }).click();
  await page.waitForTimeout(300);
  await page.screenshot({ path: `${dir}/inbox-mentions-390.png` });
  await page.getByRole("tab", { name: /Tất cả/ }).click();
  await page.waitForTimeout(300);
  await page.screenshot({ path: `${dir}/inbox-all-390.png` });
  await page.evaluate(() => document.querySelectorAll("*").forEach((e) => { if (e.scrollWidth > e.clientWidth + 5) (e as HTMLElement).scrollLeft = 10000; }));
  await page.waitForTimeout(300);
  await page.screenshot({ path: `${dir}/inbox-read-390.png` });
});
