import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page } from "@playwright/test";

/**
 * Review of the Activity tab of the document side panel (UC-COL-D09) in the states no artboard draws: the feed with
 * its lines, loading, and a failed read with Try again. The tab sits in the Final-Docs-2 side panel, whose tab strip is
 * measured by design-fidelity-docs. At 1440, 1024 and 390 px, light and dark, in Vietnamese: the panel stays inside the
 * viewport (no sideways scroll), no serious axe violation, and at 390 px the retry is a 44 px target. `WM_SHOTS_DIR`
 * writes a screenshot of each state for review.
 *
 * Run once per world: plain (feed); `VITE_MOCK_LATENCY=slow` (loading);
 * `VITE_MOCK_FAULTS="GET /activity=500"` (error with Try again).
 */
const persona = process.env.VITE_MOCK_PERSONA ?? "owner";
const scenario = process.env.VITE_MOCK_STATE ?? "default";
const faults = process.env.VITE_MOCK_FAULTS ?? "";
const latency = process.env.VITE_MOCK_LATENCY ?? "instant";
const shots = process.env.WM_SHOTS_DIR ?? "";
const DOC = "/workspaces/mock-workspace-primary/docs/mock-doc-invoice-process";

const world = faults.includes("GET /activity")
  ? "error"
  : latency === "slow"
    ? "loading"
    : faults === "" && scenario === "default" && persona === "owner"
      ? "feed"
      : "other";

async function open(page: Page, width: number, dark: boolean) {
  await page.setViewportSize({ width, height: width < 600 ? 844 : 900 });
  await page.addInitScript(
    (mode) => {
      try {
        window.localStorage.setItem("notrelix-locale", "vi");
        window.localStorage.setItem("notrelix-theme-mode", mode);
      } catch {
        // Private mode: the defaults apply.
      }
    },
    dark ? "dark" : "light",
  );
  await page.goto(DOC);
  // On a phone the side panel starts closed; the More sheet opens it on Activity.
  if (width < 600) {
    await page.getByRole("button", { name: "Thêm tuỳ chọn" }).click();
    await page
      .getByRole("dialog", { name: "Thêm" })
      .getByRole("button", { name: "Hoạt động" })
      .click();
  }
  const tab = page.getByRole("tab", { name: "Hoạt động" });
  // Under slow latency the page itself takes several round trips to open.
  await expect(tab).toBeVisible({ timeout: 20000 });
  await tab.click();
  return page.getByRole("region", { name: "Hoạt động của trang" });
}

for (const width of [1440, 1024, 390]) {
  for (const dark of [false, true]) {
    const name = `${width} px ${dark ? "dark" : "light"}`;
    test(`page activity ${world}, ${name}`, async ({ page }) => {
      test.skip(world === "other", "Needs a known world");
      const panel = await open(page, width, dark);
      await expect(panel).toBeVisible();
      if (world === "feed") {
        const lines = panel.getByRole("listitem");
        await expect(lines).toHaveCount(6);
        // Newest first, the actor in bold, the phrase in the reader's language.
        await expect(lines.first()).toContainText("Trần Thu Lan");
        await expect(lines.last()).toContainText("tạo trang");
      }
      if (world === "error") {
        await expect(panel.getByRole("alert")).toBeVisible();
        await expect(
          panel.getByRole("button", { name: /Thử lại/ }),
        ).toBeVisible();
      }
      if (world === "loading")
        await expect(panel.getByRole("status")).toBeVisible({ timeout: 3000 });
      await page.waitForTimeout(700);
      if (shots)
        await page.screenshot({
          path: `${shots}/doc-activity-${world}-${width}-${dark ? "dark" : "light"}.png`,
        });

      const overflow = await page.evaluate(
        () => document.documentElement.scrollWidth - window.innerWidth,
      );
      expect(overflow, "no sideways scroll").toBeLessThanOrEqual(0);
      const clipped = await panel.evaluate((root) => {
        const frame = root.getBoundingClientRect();
        return [...root.querySelectorAll<HTMLElement>("p, span, b, button")]
          .filter((el) => el.offsetParent !== null)
          .filter((el) => el.getBoundingClientRect().right > frame.right + 1)
          .map((el) => el.textContent?.slice(0, 30));
      });
      expect(clipped, "nothing runs past the panel").toEqual([]);

      const serious = (
        await new AxeBuilder({ page }).analyze()
      ).violations.filter((v) =>
        ["serious", "critical"].includes(v.impact ?? ""),
      );
      expect(serious.map((v) => v.id)).toEqual([]);

      if (width === 390 && world === "error") {
        const small = await panel
          .getByRole("button", { name: /Thử lại/ })
          .evaluate((b) => b.getBoundingClientRect().height);
        expect(small, "44 px target").toBeGreaterThanOrEqual(43.5);
      }
    });
  }
}
