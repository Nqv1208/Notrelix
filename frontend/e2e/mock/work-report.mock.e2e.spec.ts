import { expect, test, type Page } from "@playwright/test";
import { analyzeA11y } from "../ui/support/a11y";

const scenario = process.env.VITE_MOCK_STATE ?? "default";
const WORK_REPORT = "/workspaces/mock-workspace-primary/reports?view=work";

test.beforeEach(async ({ page }) => {
  test.skip(scenario !== "default", "Assertions need the default world data");
  await page.addInitScript(() => {
    try {
      window.localStorage.setItem("notrelix-locale", "vi");
    } catch {
      // Private mode: the default locale applies.
    }
  });
});

async function open(page: Page) {
  await page.goto(WORK_REPORT);
  await expect(page.getByRole("heading", { name: "Báo cáo" })).toBeVisible();
  await expect(
    page.getByRole("region", { name: "Hạng mục theo trạng thái" }),
  ).toBeVisible();
}

test("the work report says when its figures were counted and that weeks run on UTC", async ({
  page,
}) => {
  await open(page);
  await expect(
    page.getByText(/Số liệu được đếm trực tiếp lúc \d\d\/\d\d \d\d:\d\d UTC\./),
  ).toBeVisible();
  await expect(
    page.getByText("Tuần bắt đầu vào thứ Hai lúc 00:00 UTC."),
  ).toBeVisible();
});

test("a longer period redraws the weekly bars and names the period", async ({
  page,
}) => {
  await open(page);
  await expect(
    page.getByRole("region", { name: "Hoàn thành mỗi tuần, 8 tuần gần nhất" }),
  ).toBeVisible();
  await page.getByLabel("Khoảng thời gian").click();
  await page.getByRole("option", { name: "26 tuần gần nhất" }).click();
  await expect(
    page.getByRole("region", { name: "Hoàn thành mỗi tuần, 26 tuần gần nhất" }),
  ).toBeVisible();
});

test("narrowing to one board shows the assignee region", async ({ page }) => {
  await open(page);
  await page
    .getByRole("group", { name: "Phạm vi báo cáo" })
    .getByRole("combobox")
    .first()
    .click();
  await page.getByRole("option").nth(1).click();
  await expect(
    page.getByRole("region", { name: "Hạng mục theo người phụ trách" }),
  ).toBeVisible();
});

for (const width of [1440, 1024, 390]) {
  test(`the work report fits ${width}px without sideways scroll and has no serious accessibility violation`, async ({
    page,
  }) => {
    await page.setViewportSize({ width, height: 900 });
    await open(page);
    const overflow = await page.evaluate(
      () => document.documentElement.scrollWidth - window.innerWidth,
    );
    expect(overflow).toBeLessThanOrEqual(0);
    const { violations } = await analyzeA11y(page);
    expect(
      violations
        .filter((v) => v.impact === "serious" || v.impact === "critical")
        .map((v) => `${v.id}: ${v.nodes.length}`),
    ).toEqual([]);
  });
}
