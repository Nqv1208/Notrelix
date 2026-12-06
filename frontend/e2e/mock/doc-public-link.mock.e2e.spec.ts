import { expect, test, type Page } from "@playwright/test";

/**
 * The public link section of a page's Share dialog in the mock world (owner persona, the Kế toán process page):
 * off while the workspace switch is off, then create, list with expiry and turn off with a confirmation once an
 * admin switches public page links on. The mock world resets on every page load, so the switch is turned on in the
 * app and the page is reached by in-app navigation afterwards.
 */
const persona = process.env.VITE_MOCK_PERSONA ?? "owner";
const scenario = process.env.VITE_MOCK_STATE ?? "default";
const faults = process.env.VITE_MOCK_FAULTS ?? "";
const WORKSPACE = "/workspaces/mock-workspace-primary";
const DOC = `${WORKSPACE}/docs/mock-doc-invoice-process`;

test.skip(
  persona !== "owner" || scenario !== "default" || faults !== "",
  "Owner checks need the default owner world without faults",
);
test.use({ viewport: { width: 1440, height: 900 } });

async function openDoc(page: Page) {
  await page.addInitScript(() => {
    try {
      window.localStorage.setItem("notrelix-locale", "vi");
      window.localStorage.setItem("notrelix-system-rail", "pinned");
    } catch {
      // Private mode: the defaults apply.
    }
  });
  await page.goto(DOC);
  await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
}

/** Client-side navigation: a reload would reset the mock world. */
async function goInApp(page: Page, path: string) {
  await page.evaluate((to) => {
    window.history.pushState({}, "", to);
    window.dispatchEvent(new PopStateEvent("popstate"));
  }, path);
}

/** An admin switches public page links on in the workspace settings and saves. */
async function allowPublicLinks(page: Page) {
  await goInApp(page, `${WORKSPACE}/settings`);
  const toggle = page.getByRole("switch", {
    name: /Cho phép liên kết công khai của trang/,
  });
  await toggle.click();
  const save = page
    .locator("section")
    .filter({ has: toggle })
    .getByRole("button", { name: "Lưu thay đổi" });
  await save.click();
  await expect(save).toBeDisabled();
}

const share = (page: Page) =>
  page.getByRole("button", { name: /^Chia sẻ/ }).first();

test("the public link section says the workspace turned links off, and offers no create", async ({
  page,
}) => {
  await openDoc(page);
  await share(page).click();
  const dialog = page.getByRole("dialog");
  await expect(dialog.getByText("Liên kết công khai").first()).toBeVisible();
  await expect(
    dialog.getByText(/Workspace đang tắt liên kết công khai/),
  ).toBeVisible();
  await expect(
    dialog.getByRole("button", { name: "Tạo liên kết công khai" }),
  ).toHaveCount(0);
});

test("creates a link, lists it with its expiry and turns it off after a confirmation", async ({
  page,
}) => {
  await openDoc(page);
  await allowPublicLinks(page);
  await goInApp(page, DOC);
  await expect(page.getByRole("heading", { level: 1 })).toBeVisible();

  await share(page).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("button", { name: "Tạo liên kết công khai" }).click();
  await expect(
    dialog.getByRole("textbox", { name: "Địa chỉ liên kết công khai" }),
  ).toHaveValue(/.+/);
  await dialog.getByRole("button", { name: "Ẩn địa chỉ" }).click();

  const row = dialog.getByText(/^Đang bật · hết hạn \d\d\/\d\d\/\d{4}$/);
  await expect(row).toHaveCount(1);

  await dialog.getByRole("button", { name: "Tắt", exact: true }).click();
  await expect(dialog.getByRole("alert")).toContainText("Tắt liên kết này?");
  await dialog.getByRole("button", { name: "Tắt liên kết" }).click();
  await expect(row).toHaveCount(0);
  await expect(
    dialog.getByRole("textbox", { name: "Địa chỉ liên kết công khai" }),
  ).toHaveCount(0);
});

test("keeping a link leaves it listed", async ({ page }) => {
  await openDoc(page);
  await allowPublicLinks(page);
  await goInApp(page, DOC);
  await share(page).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("button", { name: "Tạo liên kết công khai" }).click();
  await dialog.getByRole("button", { name: "Ẩn địa chỉ" }).click();
  await dialog.getByRole("button", { name: "Tắt", exact: true }).click();
  await dialog.getByRole("button", { name: "Giữ lại" }).click();
  await expect(dialog.getByText(/^Đang bật · hết hạn/)).toHaveCount(1);
});
