import { expect, test, type Locator, type Page } from "@playwright/test";
import { analyzeA11y } from "../ui/support/a11y";

/**
 * The dashboards against the design canvas artboard Final-Reports, light, 1440 x 900, every box within 1 px:
 *
 *   python3 -I docs/design/mockups/2026-10/render.py Final-Reports.dc.html out.html state=<state> mode=sang nav=an
 *
 * States: danh-sach (the list), tong-quan (a dashboard), sua-bo-cuc (its layout editor), them-widget (the add dialog),
 * mot-phan (a dashboard with boards hidden from the viewer) and trong (a dashboard with no widget). The artboard draws
 * the four shipped kinds only (items by status, completed against created, open items per person, overdue items) and
 * no filter bar, export or reload. Only the page area is compared: the sidebar is the Final-* shell, which the
 * workspace specs own. The names, lines and figures are the mock world's, so a box that depends on a name's width is
 * compared only where the seed's name gives the artboard's width.
 *
 * The list is also drawn at 1024 (the Ana-List-T board, state=danh-sach-t: no scope column) and 390 (Ana-Manage-M, state=danh-sach-m:
 * stacked cards, a tab strip that scrolls sideways). Both numbers come from the rendered artboards, 248 px / 0 px sidebar and
 * the 48 px mobile top bar being the shell's.
 */
const LIST = "/workspaces/mock-workspace-primary/reports";
const REPORT = (id: string) => `${LIST}?report=${id}`;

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
    width: 393,
    height: 34,
  });
  await expectBox(page.getByRole("link", { name: "Báo cáo công việc" }), {
    x: 1128,
    y: 28.1,
    width: 145.4,
    height: 32,
  });
  await expectBox(page.getByRole("button", { name: "Tạo báo cáo" }), {
    x: 1281.4,
    y: 28.1,
    width: 130.6,
    height: 32,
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

async function expectNoSideScroll(page: Page, width: number) {
  const scrollWidth = await page.evaluate(
    () => document.documentElement.scrollWidth,
  );
  expect(scrollWidth, "the page does not scroll sideways").toBeLessThanOrEqual(
    width,
  );
}

test.describe("the list at 1024", () => {
  test.use({ viewport: { width: 1024, height: 768 } });

  test("the dashboard list boxes match Final-Reports danh-sach-t, light", async ({
    page,
  }) => {
    await open(page);
    await expectNoSideScroll(page, 1024);
    await expect(
      page.getByRole("columnheader", { name: "Phạm vi" }),
    ).toHaveCount(0);
    await expectBox(page.getByRole("heading", { level: 1, name: "Báo cáo" }), {
      x: 276,
      y: 38.1,
      height: 30,
    });
    await expectBox(page.getByText(/^Báo cáo tổng hợp số liệu/), {
      x: 276,
      y: 74.1,
      width: 720,
      height: 19.6,
    });
    await expectBox(page.getByRole("group", { name: "Lọc báo cáo" }), {
      x: 276,
      y: 109.7,
      width: 393,
      height: 34,
    });
    await expectBox(page.getByRole("link", { name: "Báo cáo công việc" }), {
      x: 712,
      y: 28.1,
      width: 145.4,
      height: 32,
    });
    await expectBox(page.getByRole("button", { name: "Tạo báo cáo" }), {
      x: 865.4,
      y: 28.1,
      width: 130.6,
      height: 32,
    });
    await expectBox(page.getByRole("table", { name: "Báo cáo" }), {
      x: 276,
      y: 157.7,
      width: 720,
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
      await expectBox(rows.nth(index), { x: 277, width: 718, ...want });
    const cells = rows.first().getByRole("cell");
    await expect(cells).toHaveCount(4);
    const columns = [
      { x: 293, width: 274 },
      { x: 581, width: 160 },
      { x: 755, width: 110 },
      { x: 879, width: 100 },
    ];
    for (const [index, want] of columns.entries())
      await expectBox(cells.nth(index), want);
    await expectBox(page.getByText(/^Xoá một báo cáo chỉ xoá/), {
      x: 276,
      y: 402.7,
      height: 19.4,
    });
  });
});

test.describe("the list at 390", () => {
  test.use({ viewport: { width: 390, height: 844 } });

  test("the dashboard list boxes match Final-Reports danh-sach-m, light", async ({
    page,
  }) => {
    await open(page);
    await expectNoSideScroll(page, 390);
    await expect(
      page.getByRole("columnheader", { name: "Phạm vi" }),
    ).toHaveCount(0);
    await expectBox(page.getByRole("heading", { level: 1, name: "Báo cáo" }), {
      x: 28,
      y: 86.1,
      height: 30,
    });
    await expectBox(page.getByText(/^Báo cáo tổng hợp số liệu/), {
      x: 28,
      y: 168.1,
      width: 334,
      height: 58.7,
    });
    await expectBox(page.getByRole("link", { name: "Báo cáo công việc" }), {
      x: 28,
      y: 130.1,
      width: 145.4,
      height: 32,
    });
    await expectBox(page.getByRole("button", { name: "Tạo báo cáo" }), {
      x: 181.4,
      y: 130.1,
      width: 130.6,
      height: 32,
    });
    const tabs = page.getByRole("group", { name: "Lọc báo cáo" });
    const strip = await tabs.evaluate((element) => ({
      overflowX: getComputedStyle(element).overflowX,
      fits: element.scrollWidth <= element.clientWidth + 1,
    }));
    expect(strip.overflowX, "the tab strip scrolls sideways").toBe("auto");
    expect(strip.fits, "the four tabs fit at 390").toBe(true);
    const buttons = tabs.getByRole("button");
    const tabBoxes = [
      { x: 31, width: 68 },
      { x: 101, width: 99.3 },
      { x: 202.4, width: 64.3 },
      { x: 268.7, width: 79.2 },
    ];
    for (const [index, want] of tabBoxes.entries())
      await expectBox(buttons.nth(index), { y: 245.8, height: 28, ...want });
    await expectBox(page.getByText("Chỉ hiện báo cáo bạn được xem"), {
      x: 28,
      y: 284.8,
      width: 334,
      height: 17.4,
    });
    await expectBox(page.getByRole("table", { name: "Báo cáo" }), {
      x: 28,
      y: 316.2,
      width: 334,
      height: 376.2,
    });
    const rows = page.getByRole("row").filter({ has: page.getByRole("cell") });
    await expect(rows).toHaveCount(3);
    const cards = [
      { y: 316.2, height: 118.1 },
      { y: 444.3, height: 119.1 },
      { y: 573.4, height: 119.1 },
    ];
    for (const [index, want] of cards.entries())
      await expectBox(rows.nth(index), { x: 28, width: 334, ...want });
    // Name, owner, access and update time of each card; the owner and access widths follow the third seed's longer owner.
    const lines = [
      [
        { x: 43, y: 328.2, width: 304, height: 37.7 },
        { x: 43, y: 373.9, width: 125.3, height: 22 },
        { x: 180.3, y: 374.5, width: 84.5, height: 20.9 },
        { x: 43, y: 403.9, width: 304, height: 17.4 },
      ],
      [
        { x: 43, y: 457.3, width: 304, height: 37.7 },
        { x: 43, y: 503, width: 125.3, height: 22 },
        { x: 180.3, y: 503.5, width: 84.5, height: 20.9 },
        { x: 43, y: 533, width: 304, height: 17.4 },
      ],
      [
        { x: 43, y: 586.4, width: 304, height: 37.7 },
        { x: 43, y: 632, width: 155.3, height: 22 },
        { x: 210.3, y: 632.6, width: 67, height: 20.9 },
        { x: 43, y: 662, width: 304, height: 17.4 },
      ],
    ];
    for (const [rowIndex, row] of lines.entries()) {
      const cells = rows.nth(rowIndex).getByRole("cell");
      await expect(cells).toHaveCount(4);
      for (const [cellIndex, want] of row.entries())
        await expectBox(cells.nth(cellIndex), want);
    }
    await expectBox(page.getByText(/^Xoá một báo cáo chỉ xoá/), {
      x: 28,
      y: 706.4,
      width: 334,
      height: 38.8,
    });
  });
});

for (const [width, height] of [
  [1440, 900],
  [1024, 768],
  [390, 844],
] as const) {
  test(`the list at ${width} has no serious accessibility violation and keeps its table roles`, async ({
    page,
  }) => {
    await page.setViewportSize({ width, height });
    await open(page);
    await expect(page.getByRole("table", { name: "Báo cáo" })).toBeVisible();
    await expect(
      page.getByRole("columnheader", { name: "Báo cáo" }),
    ).toHaveCount(1);
    await expect(
      page.getByRole("columnheader", { name: "Cập nhật" }),
    ).toHaveCount(1);
    const { violations } = await analyzeA11y(page);
    expect(
      violations
        .filter((v) => v.impact === "serious" || v.impact === "critical")
        .map((v) => `${v.id}: ${v.nodes.length}`),
    ).toEqual([]);
  });
}

async function openReport(page: Page, id: string, title: string) {
  await page.goto(REPORT(id));
  await expect(
    page.getByRole("heading", { level: 1, name: title }),
  ).toBeVisible({ timeout: 90_000 });
  await page.waitForTimeout(600);
}

const f = (page: Page, key: string, nth = 0) =>
  page.locator(`[data-f="${key}"]`).nth(nth);

test("the dashboard boxes match Final-Reports tong-quan, light", async ({
  page,
}) => {
  await openReport(page, "mock-dashboard-erp", "Tổng quan triển khai ERP Q4");
  await expectBox(f(page, "dhd"), { x: 256, y: 0, width: 1184, height: 88.3 });
  await expectBox(f(page, "crumb"), {
    x: 284,
    y: 16,
    width: 335.6,
    height: 18.1,
  });
  await expectBox(f(page, "h1"), { x: 284, y: 34.1, width: 335.6, height: 30 });
  await expectBox(f(page, "chip"), {
    x: 633.6,
    y: 35.1,
    width: 124.6,
    height: 26,
  });
  await expectBox(f(page, "acts"), {
    x: 1299.5,
    y: 24.1,
    width: 112.5,
    height: 32,
  });
  await expectBox(page.getByRole("button", { name: "Sửa" }), {
    x: 1299.5,
    y: 24.1,
    width: 72.5,
    height: 32,
  });
  await expectBox(f(page, "dmeta"), {
    x: 284,
    y: 70.1,
    width: 1128,
    height: 18.1,
  });
  await expectBox(f(page, "dcol"), {
    x: 256,
    y: 88.3,
    width: 1184,
    height: 811.8,
  });
  const widgets = [
    { x: 284, y: 102.3, width: 685.5, height: 225.6 },
    { x: 284, y: 341.9, width: 685.5, height: 170.8 },
    { x: 284, y: 526.6, width: 685.5, height: 189.5 },
    { x: 983.5, y: 102.3, width: 428.5, height: 352.6 },
  ];
  await expect(page.locator('[data-f="wg"]')).toHaveCount(4);
  for (const [index, want] of widgets.entries())
    await expectBox(f(page, "wg", index), want);
  await expectBox(f(page, "wgh", 0), {
    x: 301,
    y: 118.7,
    width: 189.3,
    height: 21,
  });
  await expectBox(f(page, "wgh", 3), {
    x: 1000.5,
    y: 118.7,
    width: 180.8,
    height: 21,
  });
  await expectBox(f(page, "wu", 0), {
    x: 301,
    y: 143.3,
    width: 651.5,
    height: 18,
  });
  await expectBox(f(page, "flow"), {
    x: 301,
    y: 171.3,
    width: 651.5,
    height: 116.9,
  });
  await expectBox(f(page, "lg", 0), {
    x: 301,
    y: 296.2,
    width: 651.5,
    height: 16.7,
  });
  await expectBox(f(page, "sbar"), {
    x: 301,
    y: 410.9,
    width: 651.5,
    height: 16,
  });
  await expectBox(f(page, "slab"), {
    x: 301,
    y: 434.9,
    width: 651.5,
    height: 37.4,
  });
  await expectBox(f(page, "rate"), {
    x: 301,
    y: 480.3,
    width: 651.5,
    height: 17.4,
  });
  await expectBox(f(page, "drrow", 0), {
    x: 293,
    y: 595.6,
    width: 667.5,
    height: 52.2,
  });
  await expectBox(f(page, "drrow", 1), {
    x: 293,
    y: 647.9,
    width: 667.5,
    height: 53.2,
  });
  await expectBox(f(page, "wkh"), {
    x: 1000.5,
    y: 171.3,
    width: 394.5,
    height: 19.9,
  });
  await expect(page.locator('[data-f="wk"]')).toHaveCount(8);
  for (const [index, y] of [
    191.2, 219.2, 247.2, 275.2, 303.2, 331.2, 359.2, 387.2,
  ].entries())
    await expectBox(f(page, "wk", index), {
      x: 1000.5,
      y,
      width: 394.5,
      height: 28,
    });
  await expectBox(f(page, "lg", 1), {
    x: 1000.5,
    y: 423.2,
    width: 394.5,
    height: 16.7,
  });
});

test("the layout editor boxes match Final-Reports sua-bo-cuc, light", async ({
  page,
}) => {
  await openReport(page, "mock-dashboard-erp", "Tổng quan triển khai ERP Q4");
  await page.getByRole("button", { name: "Sửa", exact: true }).click();
  await page.waitForTimeout(600);
  const bar = page.getByRole("region", { name: "Sửa bố cục báo cáo" });
  await expectBox(bar, { x: 256, y: 0, width: 1184, height: 49 });
  await expectBox(bar.getByRole("button", { name: "Thêm widget" }), {
    x: 1185.3,
    y: 10,
    width: 124.6,
    height: 28,
  });
  await expectBox(bar.getByRole("button", { name: "Huỷ" }), {
    x: 1316,
    y: 10,
    width: 45.5,
    height: 28,
  });
  await expectBox(bar.getByRole("button", { name: "Lưu" }), {
    x: 1367.4,
    y: 10,
    width: 44.6,
    height: 28,
  });
  await expectBox(f(page, "dhd"), { x: 256, y: 49, width: 1184, height: 88.3 });
  await expectBox(f(page, "h1"), { x: 284, y: 83.1, width: 335.6, height: 30 });
  await expectBox(f(page, "chip"), {
    x: 633.6,
    y: 84.1,
    width: 124.6,
    height: 26,
  });
  await expectBox(f(page, "dmeta"), {
    x: 284,
    y: 119.1,
    width: 1128,
    height: 18.1,
  });
  await expectBox(f(page, "dcol"), {
    x: 256,
    y: 149.3,
    width: 1184,
    height: 750.8,
  });
  const widgets = [
    { x: 284, y: 163.3, width: 685.5, height: 225.6 },
    { x: 284, y: 402.9, width: 685.5, height: 174.8 },
    { x: 284, y: 591.6, width: 685.5, height: 189.5 },
    { x: 983.5, y: 163.3, width: 428.5, height: 356.6 },
  ];
  for (const [index, want] of widgets.entries())
    await expectBox(f(page, "wg", index), want);
  await expectBox(f(page, "wgh", 0), {
    x: 301,
    y: 179.7,
    width: 189.3,
    height: 21,
  });
  await expectBox(f(page, "wgh", 1), {
    x: 301,
    y: 421.3,
    width: 146,
    height: 21,
  });
  const wide = f(page, "wg", 0).getByRole("button");
  await expectBox(wide.nth(0), { x: 679.5, y: 176.3, width: 28, height: 28 });
  await expectBox(wide.nth(1), {
    x: 711.5,
    y: 176.3,
    width: 104.1,
    height: 28,
  });
  await expectBox(wide.nth(2), {
    x: 819.6,
    y: 176.3,
    width: 132.9,
    height: 28,
  });
  const half = f(page, "wg", 1).getByRole("button");
  await expectBox(half.nth(0), { x: 852.5, y: 417.9, width: 28, height: 28 });
  await expectBox(half.nth(1), { x: 884.5, y: 415.9, width: 32, height: 32 });
  await expectBox(half.nth(2), { x: 920.5, y: 415.9, width: 32, height: 32 });
  const side = f(page, "wg", 3).getByRole("button");
  await expectBox(side.nth(2), { x: 1363, y: 176.3, width: 32, height: 32 });
  await expectBox(page.getByRole("button", { name: "Thêm widget" }).last(), {
    x: 983.5,
    y: 533.9,
    width: 428.5,
    height: 64,
  });
});

test("the add widget dialog boxes match Final-Reports them-widget, light", async ({
  page,
}) => {
  await openReport(page, "mock-dashboard-erp", "Tổng quan triển khai ERP Q4");
  await page.getByRole("button", { name: "Sửa", exact: true }).click();
  await page.getByRole("button", { name: "Thêm widget" }).first().click();
  const dialog = page.getByRole("dialog", { name: "Thêm widget" });
  await expect(dialog.getByText("Mọi board bạn đọc được")).toBeVisible();
  await page.waitForTimeout(600);
  await expectBox(dialog, { x: 440, y: 40, width: 560, height: 635.8 });
  await expectBox(dialog.getByRole("heading", { name: "Thêm widget" }), {
    x: 460,
    y: 59,
    width: 118.2,
    height: 26.1,
  });
  await expectBox(dialog.getByRole("button", { name: "Đóng" }), {
    x: 948,
    y: 56,
    width: 32,
    height: 32,
  });
  await expectBox(dialog.getByText(/^Vào bảng điều khiển/), {
    x: 440,
    y: 92,
    width: 560,
    height: 18.8,
  });
  const kinds = [
    { x: 460, y: 148.9 },
    { x: 724, y: 148.9 },
    { x: 460, y: 231.7 },
    { x: 724, y: 231.7 },
  ];
  await expect(dialog.getByRole("radio")).toHaveCount(4);
  for (const [index, want] of kinds.entries())
    await expectBox(dialog.getByRole("radio").nth(index), {
      ...want,
      width: 256,
      height: 74.8,
    });
  await expectBox(dialog.getByText("Mọi board bạn đọc được").locator(".."), {
    x: 460,
    y: 344.7,
    width: 520,
    height: 180,
  });
  await expectBox(dialog.locator("#dash-add-weeks"), {
    x: 460,
    y: 562.8,
    width: 254,
    height: 36,
  });
  await expectBox(dialog.locator("#dash-add-name"), {
    x: 726,
    y: 562.8,
    width: 254,
    height: 34,
  });
  await expectBox(dialog.getByRole("button", { name: "Huỷ" }), {
    x: 811,
    y: 627.8,
    width: 50.4,
    height: 32,
  });
  await expectBox(dialog.getByRole("button", { name: "Thêm widget" }), {
    x: 869.4,
    y: 627.8,
    width: 110.6,
    height: 32,
  });
});

test("a dashboard with boards hidden matches Final-Reports mot-phan, light", async ({
  page,
}) => {
  await openReport(page, "mock-dashboard-team", "Báo cáo tuần Ban giám đốc");
  await expectBox(f(page, "dhd"), { x: 256, y: 0, width: 1184, height: 88.3 });
  await expectBox(f(page, "crumb"), {
    x: 284,
    y: 16,
    width: 324.1,
    height: 18.1,
  });
  await expectBox(f(page, "h1"), { x: 284, y: 34.1, width: 324.1, height: 30 });
  await expectBox(f(page, "chip"), {
    x: 622.1,
    y: 35.1,
    width: 124.6,
    height: 26,
  });
  await expectBox(f(page, "acts"), { x: 1380, y: 24.1, width: 32, height: 32 });
  await expectBox(f(page, "dmeta"), {
    x: 284,
    y: 70.1,
    width: 1128,
    height: 18.1,
  });
  await expectBox(f(page, "hidden"), {
    x: 284,
    y: 102.3,
    width: 1128,
    height: 41.5,
  });
  await expect(page.locator('[data-f="wg"]')).toHaveCount(2);
  await expectBox(f(page, "wg", 0), {
    x: 284,
    y: 157.8,
    width: 685.5,
    height: 196.2,
  });
  await expectBox(f(page, "wg", 1), {
    x: 983.5,
    y: 157.8,
    width: 428.5,
    height: 136.3,
  });
  await expectBox(f(page, "wgh", 0), {
    x: 301,
    y: 174.2,
    width: 146,
    height: 21,
  });
  await expectBox(f(page, "sbar"), {
    x: 301,
    y: 226.8,
    width: 651.5,
    height: 16,
  });
  await expectBox(f(page, "rate"), {
    x: 301,
    y: 296.1,
    width: 651.5,
    height: 17.4,
  });
  await expectBox(f(page, "hid", 0), {
    x: 301,
    y: 321.5,
    width: 651.5,
    height: 17.4,
  });
  await expectBox(page.getByText(/^Bạn không mở được board nào/), {
    x: 1000.5,
    y: 198.8,
    width: 394.5,
    height: 37.5,
  });
  await expectBox(f(page, "hid", 1), {
    x: 1000.5,
    y: 244.3,
    width: 394.5,
    height: 34.8,
  });
});

test("a dashboard with no widget matches Final-Reports trong, light", async ({
  page,
}) => {
  await openReport(page, "mock-dashboard-mine", "Bảng nháp của tôi");
  await expectBox(f(page, "dhd"), { x: 256, y: 0, width: 1184, height: 103.3 });
  await expectBox(f(page, "crumb"), {
    x: 284,
    y: 16,
    width: 212.8,
    height: 18.1,
  });
  await expectBox(f(page, "h1"), { x: 284, y: 34.1, width: 212.8, height: 30 });
  await expectBox(page.getByRole("button", { name: "Đổi tên báo cáo" }), {
    x: 510.8,
    y: 32.1,
    width: 32,
    height: 32,
  });
  await expectBox(f(page, "chip"), {
    x: 556.8,
    y: 35.1,
    width: 115.3,
    height: 26,
  });
  await expectBox(f(page, "acts"), {
    x: 1136,
    y: 24.1,
    width: 276,
    height: 32,
  });
  await expectBox(page.getByRole("button", { name: "Chia sẻ" }), {
    x: 1136,
    y: 24.1,
    width: 95.5,
    height: 32,
  });
  await expectBox(page.getByRole("button", { name: "Thêm widget" }).first(), {
    x: 1239.4,
    y: 24.1,
    width: 132.6,
    height: 32,
  });
  await expectBox(
    page.getByRole("button", { name: "Thêm thao tác cho báo cáo" }),
    { x: 1380, y: 24.1, width: 32, height: 32 },
  );
  await expectBox(f(page, "dmeta"), {
    x: 284,
    y: 70.1,
    width: 1128,
    height: 18.1,
  });
  await expectBox(
    page.getByRole("heading", {
      level: 2,
      name: "Bảng điều khiển này chưa có widget nào",
    }),
    { x: 284, y: 123.3, width: 880, height: 23.2 },
  );
  await expectBox(page.getByText(/^Thêm widget để xem việc theo trạng thái/), {
    x: 284,
    y: 158.4,
    width: 880,
    height: 37.7,
  });
  await expectBox(page.getByRole("button", { name: "Thêm widget" }).last(), {
    x: 284,
    y: 212.1,
    width: 880,
    height: 64,
  });
});
