import { expect, test, type Page } from "@playwright/test";
import { analyzeA11y } from "../ui/support/a11y";

/** The serious and critical violations: the list rows are anchors that carry the minor row role of the Final table. */
async function seriousViolations(page: Page) {
  return (await analyzeA11y(page)).violations.filter(
    (violation) =>
      violation.impact === "serious" || violation.impact === "critical",
  );
}

const scenario = process.env.VITE_MOCK_STATE ?? "default";
const LIST = "/workspaces/mock-workspace-primary/reports";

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

async function openList(page: Page) {
  await page.goto(LIST);
  await expect(
    page.getByRole("heading", { level: 1, name: "Báo cáo" }),
  ).toBeVisible();
  await expect(page.getByRole("table", { name: "Báo cáo" })).toBeVisible();
}

async function openDashboard(page: Page, name: string) {
  await openList(page);
  await page.getByRole("row", { name: new RegExp(name) }).click();
  await expect(page.getByRole("heading", { level: 1, name })).toBeVisible();
}

test("the list shows the dashboards the person may open, with the archived ones on their own tab", async ({
  page,
}) => {
  await openList(page);
  for (const name of [
    "Tổng quan triển khai ERP Q4",
    "Báo cáo tuần Ban giám đốc",
    "Bảng nháp của tôi",
  ])
    await expect(
      page.getByRole("row", { name: new RegExp(name) }),
    ).toBeVisible();
  await expect(page.getByText("Báo cáo quý 3")).toHaveCount(0);
  expect(await seriousViolations(page)).toEqual([]);
  await page.getByRole("button", { name: /Đã lưu trữ/ }).click();
  await expect(page.getByRole("row", { name: /Báo cáo quý 3/ })).toBeVisible();
  await expect(page.getByText("Bảng nháp của tôi")).toHaveCount(0);
});

test("a dashboard draws its four kinds and offers no filter, export or reload", async ({
  page,
}) => {
  await openDashboard(page, "Tổng quan triển khai ERP Q4");
  for (const title of [
    "Hoàn thành so với tạo mới",
    "Việc theo trạng thái",
    "Việc quá hạn",
    "Việc đang mở theo người",
  ])
    await expect(
      page.getByRole("heading", { level: 2, name: title }),
    ).toBeVisible();
  await expect(page.getByRole("button", { name: "Xuất" })).toHaveCount(0);
  await expect(page.getByRole("button", { name: "Bộ lọc" })).toHaveCount(0);
  await expect(page.getByRole("button", { name: "Tải lại" })).toHaveCount(0);
  expect(await seriousViolations(page)).toEqual([]);
});

test("a widget naming boards the viewer may not read says so, never with a count, and one naming only such boards shows no figure", async ({
  page,
}) => {
  await openDashboard(page, "Báo cáo tuần Ban giám đốc");
  await expect(page.getByRole("note")).toContainText(
    "Một số board trong bảng điều khiển này bị ẩn với bạn",
  );
  await expect(page.getByRole("note")).not.toContainText(/\d/);
  await expect(
    page.getByText("Bạn không mở được board nào mà widget này bao gồm"),
  ).toBeVisible();
  expect(await seriousViolations(page)).toEqual([]);
});

test("the owner adds a widget of one of the four kinds to an empty dashboard", async ({
  page,
}) => {
  await openDashboard(page, "Bảng nháp của tôi");
  await expect(
    page.getByText("Bảng điều khiển này chưa có widget nào"),
  ).toBeVisible();
  await page.getByRole("button", { name: "Thêm widget" }).first().click();
  const dialog = page.getByRole("dialog", { name: "Thêm widget" });
  await expect(dialog).toBeVisible();
  await dialog.getByRole("radio", { name: /Việc quá hạn/ }).click();
  await dialog.getByRole("button", { name: "Thêm widget" }).click();
  await expect(dialog).toBeHidden();
  await expect(
    page.getByRole("heading", { level: 2, name: "Việc quá hạn" }),
  ).toBeVisible();
});

test("the owner archives a dashboard, sees it read only, and restores it", async ({
  page,
}) => {
  await openDashboard(page, "Bảng nháp của tôi");
  await page.getByRole("button", { name: "Thêm thao tác cho báo cáo" }).click();
  await page.getByRole("menuitem", { name: "Lưu trữ" }).click();
  await page.getByRole("button", { name: "Lưu trữ bảng" }).click();
  await expect(
    page.getByText("Bảng điều khiển này đã lưu trữ và chỉ để xem."),
  ).toBeVisible();
  await expect(page.getByRole("button", { name: "Sửa" })).toHaveCount(0);
  await page.getByRole("button", { name: "Khôi phục" }).click();
  await expect(
    page.getByText("Bảng điều khiển này đã lưu trữ và chỉ để xem."),
  ).toHaveCount(0);
});

test("the owner shares a dashboard with the workspace and makes it private again", async ({
  page,
}) => {
  await openDashboard(page, "Bảng nháp của tôi");
  await page.getByRole("button", { name: "Thêm thao tác cho báo cáo" }).click();
  await page.getByRole("menuitem", { name: "Chia sẻ" }).click();
  const dialog = page.getByRole("dialog", { name: "Chia sẻ báo cáo" });
  const box = dialog.getByRole("checkbox", { name: /Mọi người trong/ });
  await expect(box).not.toBeChecked();
  await box.click();
  await dialog.getByRole("button", { name: "Lưu" }).click();
  await expect(dialog).toBeHidden();
  await page.getByRole("button", { name: "Thêm thao tác cho báo cáo" }).click();
  await page.getByRole("menuitem", { name: "Chia sẻ" }).click();
  await expect(
    page
      .getByRole("dialog", { name: "Chia sẻ báo cáo" })
      .getByRole("checkbox", { name: /Mọi người trong/ }),
  ).toBeChecked();
});

test("creating a dashboard opens it, ready to rename", async ({ page }) => {
  await openList(page);
  await page.getByRole("button", { name: "Tạo báo cáo" }).click();
  await expect(
    page.getByRole("heading", { level: 1, name: "Báo cáo chưa đặt tên" }),
  ).toBeVisible();
});

test("the work report is linked from the list and narrows to a person", async ({
  page,
}) => {
  await openList(page);
  await page.getByRole("link", { name: "Báo cáo công việc" }).click();
  await expect(
    page.getByRole("region", { name: "Hạng mục theo trạng thái" }),
  ).toBeVisible();
  await page.getByRole("combobox", { name: "Người phụ trách" }).click();
  await page.getByRole("option").nth(1).click();
  await expect(
    page.getByRole("region", { name: "Hạng mục theo trạng thái" }),
  ).toBeVisible();
  expect(await seriousViolations(page)).toEqual([]);
});
