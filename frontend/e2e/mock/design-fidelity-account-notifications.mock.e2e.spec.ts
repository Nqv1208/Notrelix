import { expect, test, type Locator, type Page } from "@playwright/test";

/**
 * The account notifications page against the design canvas artboard Final-Account, state
 * `thong-bao`, at 1440 x 900, light and dark, every box within 1 px:
 *
 *   python3 -I docs/design/mockups/2026-10/render.py Final-Account.dc.html out.html \
 *     state=thong-bao mode=<sang|dem> nav=an
 *
 * Two things the artboard does not draw, both by product decision: the line "Áp dụng cho mọi workspace của bạn."
 * under the page description (owner decision 2026-11-15: one matrix for the account), which moves everything below it
 * down by its 19.5 px and the 16 px gap, so every y below the head is the artboard's plus that shift (asserted, not
 * assumed); and the pause card under the quiet hours, which moves the save button down, so the button is compared
 * by size and by its right edge.
 */
const SCOPE_SHIFT = 19.5 + 16;
// The artboard's quiet hours text names mobile ("email và thông báo di động"), which the app does not offer, so its
// description is one line where the artboard's is two: the card is one 19.4 px line shorter and the selects sit that
// much higher inside it.
const DESCRIPTION_LINE = 19.4;
const NOTIFICATIONS =
  "/workspaces/mock-workspace-primary/account/notifications";
const THEME_KEY = "notrelix-theme-mode";

test.use({ viewport: { width: 1440, height: 900 } });

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => {
    try {
      window.localStorage.setItem("notrelix-locale", "vi");
    } catch {
      // Private mode: the default locale applies.
    }
  });
});

interface Box {
  readonly x: number;
  readonly y: number;
  readonly width: number;
  readonly height: number;
}

async function open(page: Page, dark: boolean) {
  await page.addInitScript(
    ({ key, mode }) => {
      try {
        window.localStorage.setItem(key, mode);
      } catch {
        // Private mode: defaults apply.
      }
    },
    { key: THEME_KEY, mode: dark ? "dark" : "light" },
  );
  await page.goto(NOTIFICATIONS);
  await expect(
    page.getByRole("heading", { level: 2, name: "Thông báo" }),
  ).toBeVisible({ timeout: 90_000 });
  await expect(page.locator("[data-f=mx]")).toBeVisible();
  await page.waitForTimeout(400);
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

for (const dark of [false, true]) {
  test(`notifications page boxes match Final-Account thong-bao, ${dark ? "dark" : "light"}`, async ({
    page,
  }) => {
    await open(page, dark);
    await expectBox(
      page.getByRole("heading", { level: 2, name: "Thông báo" }),
      { x: 496, y: 102.6, height: 26.1 },
    );
    // The matrix: 916 wide, a 38 px head and rows of 35.4 (one line) and 52 (a note under the title).
    const table = page.locator("[data-f=mx]");
    await expectBox(table, {
      x: 496,
      y: 167.2 + SCOPE_SHIFT,
      width: 916,
      height: 370.6,
    });
    const rows = table.locator("tbody tr");
    const rowBoxes: Array<[number, number]> = [
      [206.2, 35.4],
      [241.6, 52],
      [293.6, 35.4],
      [329, 52],
      [381, 52],
      [432.9, 52],
      [484.9, 52],
    ];
    for (const [index, [y, height]] of rowBoxes.entries())
      await expectBox(rows.nth(index), {
        x: 497,
        y: y + SCOPE_SHIFT,
        width: 914,
        height,
      });
    // The artboard has three channel columns of 156 px (in the app, email, mobile); the app offers two, so its
    // columns sit where the artboard's email and mobile columns are and the first column absorbs the third.
    const boxes = table.getByRole("checkbox");
    await expectBox(boxes.nth(0), {
      x: 1167,
      y: 214.6 + SCOPE_SHIFT,
      width: 20,
      height: 20,
    });
    await expectBox(boxes.nth(1), {
      x: 1323,
      y: 214.6 + SCOPE_SHIFT,
      width: 20,
      height: 20,
    });
    // Quiet hours: a 916 x 160.4 card with three selects (110, 110, 180 wide, 32 high) and the 34 x 20 switch.
    await expectBox(page.locator("[data-f=quiet]"), {
      x: 496,
      y: 553.8 + SCOPE_SHIFT,
      width: 916,
      height: 160.4 - DESCRIPTION_LINE,
    });
    const selects = page.locator("[data-f=quiet] select");
    await expectBox(selects.nth(0), {
      x: 515,
      y: 665.3 + SCOPE_SHIFT - DESCRIPTION_LINE,
      width: 110,
      height: 32,
    });
    await expectBox(selects.nth(1), {
      x: 635,
      y: 665.3 + SCOPE_SHIFT - DESCRIPTION_LINE,
      width: 110,
      height: 32,
    });
    await expectBox(selects.nth(2), {
      x: 755,
      y: 665.3 + SCOPE_SHIFT - DESCRIPTION_LINE,
      width: 180,
      height: 32,
    });
    await expectBox(page.locator("[data-f=quiet]").getByRole("switch"), {
      x: 1359,
      y: 572.8 + SCOPE_SHIFT,
      width: 34,
      height: 20,
    });
    // The save button: 108.7 x 32 at the right edge of the 916 px column.
    await expectBox(page.getByRole("button", { name: "Lưu tùy chọn" }), {
      width: 108.7,
      height: 32,
    });
    const save = (await page
      .getByRole("button", { name: "Lưu tùy chọn" })
      .boundingBox())!;
    expect(Math.abs(save.x + save.width - 1412)).toBeLessThanOrEqual(1);
  });
}

test("the pause card grows in place under the quiet hours and moves nothing above it", async ({
  page,
}) => {
  await open(page, false);
  const pause = page.locator("[data-f=pause]");
  const quiet = (await page.locator("[data-f=quiet]").boundingBox())!;
  const closed = (await pause.boundingBox())!;
  // 16 px under the quiet hours card, 916 wide, the same card as the quiet hours.
  expect(
    Math.abs(closed.y - (quiet.y + quiet.height + 16)),
  ).toBeLessThanOrEqual(1);
  expect(Math.abs(closed.width - 916)).toBeLessThanOrEqual(1);
  const saveBefore = (await page
    .getByRole("button", { name: "Lưu tùy chọn" })
    .boundingBox())!;
  await pause.getByRole("switch").click();
  await expect(pause.getByLabel("Tạm dừng trong")).toBeVisible();
  const open_ = (await pause.boundingBox())!;
  expect(open_.y).toBe(closed.y);
  expect(open_.height).toBeGreaterThan(closed.height);
  // Everything above stays where it was; the save button follows the card down.
  expect(
    Math.abs((await page.locator("[data-f=quiet]").boundingBox())!.y - quiet.y),
  ).toBeLessThanOrEqual(1);
  const saveAfter = (await page
    .getByRole("button", { name: "Lưu tùy chọn" })
    .boundingBox())!;
  expect(
    Math.abs(saveAfter.y - saveBefore.y - (open_.height - closed.height)),
  ).toBeLessThanOrEqual(1);
});
