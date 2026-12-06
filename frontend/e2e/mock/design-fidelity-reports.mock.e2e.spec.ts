import { expect, test, type Locator, type Page } from "@playwright/test";

/**
 * The dashboard list against the design canvas artboard Final-Reports, state `danh-sach`, at 1440 x 900, light, every
 * box within 1 px:
 *
 *   python3 -I docs/design/mockups/2026-10/render.py Final-Reports.dc.html out.html state=danh-sach mode=sang nav=an
 *
 * What the artboard draws that the page does not, or the page draws that it does not, all by product decision: the
 * artboard's three tabs are Mine, Shared and All and the page has a fourth, Archived, so the width of the tab group is
 * not compared (its x, y and height are); the page head has a link to the work report beside the create button, which
 * moves nothing; the report names and their lines are the seed's, so only the boxes that do not depend on the text are
 * compared (the cell columns, the row heights and their y).
 */
const LIST = "/workspaces/mock-workspace-primary/reports";

test.use({ viewport: { width: 1440, height: 900 } });

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => {
    try {
      window.localStorage.setItem("notrelix-locale", "vi");
      window.localStorage.setItem("notrelix-theme-mode", "light");
    } catch {
      // Private mode: the defaults apply.
    }
  });
});

interface Box {
  readonly x: number;
  readonly y: number;
  readonly width: number;
  readonly height: number;
}

async function expectBox(locator: Locator, expected: Partial<Box>) {
  const actual = (await locator.first().boundingBox()) as Box | null;
  expect(actual, "element is laid out").not.toBeNull();
  for (const key of ["x", "y", "width", "height"] as const) {
    const want = expected[key];
    if (want === undefined) continue;
    expect(
      Math.abs(actual![key] - want),
      `${key}: ${actual![key]} vs ${want}`,
    ).toBeLessThanOrEqual(1);
  }
}

async function open(page: Page) {
  await page.goto(LIST);
  await expect(page.getByRole("table", { name: "Báo cáo" })).toBeVisible({
    timeout: 90_000,
  });
  await page.waitForTimeout(400);
}

test("the dashboard list boxes match Final-Reports danh-sach, light", async ({
  page,
}) => {
  await open(page);
  await expectBox(page.getByRole("heading", { level: 1, name: "Báo cáo" }), {
    x: 284,
    y: 38.1,
    height: 30,
  });
  await expectBox(page.getByText(/^Báo cáo tổng hợp số liệu/), {
    x: 284,
    y: 74.1,
    height: 19.6,
  });
  await expectBox(page.getByRole("group", { name: "Lọc báo cáo" }), {
    x: 284,
    y: 109.7,
    height: 34,
  });
  await expectBox(page.getByRole("table", { name: "Báo cáo" }), {
    x: 284,
    y: 157.7,
    width: 1128,
    height: 231,
  });
  const rows = page.getByRole("row").filter({ has: page.getByRole("cell") });
  await expect(rows).toHaveCount(3);
  const rowBoxes = [
    { y: 193.7, height: 64 },
    { y: 257.7, height: 65 },
    { y: 322.7, height: 65 },
  ];
  for (const [index, want] of rowBoxes.entries())
    await expectBox(rows.nth(index), { x: 285, width: 1126, ...want });
  const cells = rows.first().getByRole("cell");
  const columns = [
    { x: 301, width: 428 },
    { x: 743, width: 170 },
    { x: 927, width: 190 },
    { x: 1131, width: 130 },
    { x: 1275, width: 120 },
  ];
  for (const [index, want] of columns.entries())
    await expectBox(cells.nth(index), want);
  await expectBox(page.getByText(/^Xoá một báo cáo chỉ xoá/), {
    x: 284,
    y: 402.7,
    height: 19.4,
  });
});
