import { expect, test } from "@playwright/test";
import { openItem } from "./support/item-popup";

/**
 * ERP-142 in the card popup, on the mock world: the custom fields and the
 * created time, the sub-items, the links (list, add, remove), the files (list,
 * upload), following, and the history with a change just made.
 */
const persona = process.env.VITE_MOCK_PERSONA ?? "owner";
const scenario = process.env.VITE_MOCK_STATE ?? "default";
const faults = process.env.VITE_MOCK_FAULTS ?? "";
const ERP_142 = "Chuyển dữ liệu khách hàng từ hệ thống cũ sang ERP";

test.describe("Item data in the card popup (owner)", () => {
  test.skip(
    persona !== "owner" || scenario !== "default" || faults !== "",
    "Needs the default owner world without faults",
  );
  test.use({ viewport: { width: 1440, height: 900 } });

  test("the head, the created time and the custom fields", async ({ page }) => {
    const popup = await openItem(page, "mock-erp-item-142", ERP_142);
    await expect(popup.getByText("ERP-142", { exact: true })).toBeVisible();
    const fields = popup.getByRole("region", { name: "Trường tuỳ chỉnh" });
    for (const name of [
      "Phân hệ ERP Kế toán",
      "Ước lượng 40 giờ",
      "Phòng ban yêu cầu Kế toán",
    ])
      await expect(
        fields.getByRole("button", { name, exact: true }),
      ).toBeVisible();
    await expect(fields.getByText("23/09/2026 15:10")).toBeVisible();
    // Who created it stands in the history.
    await expect(
      popup.getByRole("complementary").getByText(/Nguyễn Thu Hà\s*tạo việc/),
    ).toBeVisible();
    await expect(
      popup
        .getByRole("region", { name: "Mô tả" })
        .getByRole("link", { name: "Kế hoạch chuyển đổi dữ liệu" }),
    ).toBeVisible();
  });

  test("sub-items: each child with its key and whether it is done", async ({
    page,
  }) => {
    const popup = await openItem(page, "mock-erp-item-142", ERP_142);
    const links = popup.getByRole("region", { name: "Liên kết và phụ thuộc" });
    await expect(links.getByText(/^ERP-142\.\d$/)).toHaveCount(5);
    const row = (key: string) =>
      links.getByText(key, { exact: true }).locator("..");
    for (const key of ["ERP-142.1", "ERP-142.2", "ERP-142.3"])
      await expect(row(key)).toContainText("Hoàn thành");
    for (const key of ["ERP-142.4", "ERP-142.5"])
      await expect(row(key)).toContainText("Cần làm");
  });

  test("links: three groups, add one, remove one", async ({ page }) => {
    const popup = await openItem(page, "mock-erp-item-142", ERP_142);
    const links = popup.getByRole("region", { name: "Liên kết và phụ thuộc" });
    for (const group of [/^Chặn/, /^Bị chặn bởi/, /^Liên quan/])
      await expect(links.getByText(group).first()).toBeVisible();
    await expect(links.getByText("ERP-129")).toBeVisible();

    await links.getByRole("button", { name: "Thêm liên kết" }).click();
    const panel = page.getByRole("dialog", { name: "Thêm liên kết" });
    await panel
      .getByRole("combobox", { name: "Loại liên kết" })
      .selectOption({ label: "Bị chặn bởi" });
    await panel
      .getByRole("textbox", { name: "Việc trong board" })
      .fill("ERP-150");
    await panel.getByRole("option", { name: /ERP-150/ }).click();
    await panel.getByRole("button", { name: "Thêm liên kết" }).click();
    await expect(links.getByText("ERP-150")).toBeVisible();

    await links.getByRole("button", { name: "Gỡ liên kết ERP-150" }).click();
    await expect(links.getByText("ERP-150")).toHaveCount(0);
  });

  test("files: three, and one added from the attach panel", async ({
    page,
  }) => {
    const popup = await openItem(page, "mock-erp-item-142", ERP_142);
    const files = popup.getByRole("region", { name: "Đính kèm" });
    await expect(files.getByRole("listitem")).toHaveCount(3);
    await expect(files.getByText("khach-hang-da-gop.xlsx")).toBeVisible();
    await expect(
      files.getByText(/03\/10\/2026 16:30 · 18,4 MB · Trần Minh Quân/),
    ).toBeVisible();
    await expect(
      files.getByText(/12\/10\/2026 09:12 · 2,1 MB · Đỗ Khánh Linh/),
    ).toBeVisible();
    await files.getByRole("button", { name: "Thêm đính kèm" }).click();
    await page
      .getByRole("dialog", { name: "Đính kèm" })
      .locator('input[type="file"]')
      .setInputFiles({
        name: "ghi-chu.pdf",
        mimeType: "application/pdf",
        buffer: Buffer.from("noi dung"),
      });
    await expect(files.getByText("ghi-chu.pdf")).toBeVisible();
    await expect(files.getByRole("listitem")).toHaveCount(4);
  });

  test("follow: the menu follows and unfollows", async ({ page }) => {
    const popup = await openItem(page, "mock-erp-item-142", ERP_142);
    const menu = popup.getByRole("button", { name: "Thao tác trên thẻ" });
    const follow = page.getByRole("menuitem", { name: /^Theo dõi thẻ/ });
    const unfollow = page.getByRole("menuitem", { name: /^Bỏ theo dõi thẻ/ });
    // The person follows this item at the start.
    await menu.click();
    await expect(follow).toHaveCount(0);
    await unfollow.click();
    await menu.click();
    await expect(follow).toBeVisible();
    await expect(unfollow).toHaveCount(0);
    await follow.click();
    await menu.click();
    await expect(unfollow).toBeVisible();
    await expect(follow).toHaveCount(0);
  });

  test("a number field edit is saved and stands in the history", async ({
    page,
  }) => {
    const popup = await openItem(page, "mock-erp-item-142", ERP_142);
    const fields = popup.getByRole("region", { name: "Trường tuỳ chỉnh" });
    await fields
      .getByRole("button", { name: "Ước lượng 40 giờ", exact: true })
      .click();
    const input = page.getByRole("textbox", { name: "Ước lượng" });
    await input.fill("56");
    await input.press("Enter");
    await expect(
      fields.getByRole("button", { name: "Ước lượng 56 giờ", exact: true }),
    ).toBeVisible();
    await expect(
      popup
        .getByRole("complementary")
        .getByText(/đổi Ước lượng/)
        .first(),
    ).toBeVisible();
  });
});
