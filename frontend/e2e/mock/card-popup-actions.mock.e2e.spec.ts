import { expect, test } from "@playwright/test";
import { openItem } from "./support/item-popup";

/**
 * The item actions of one work item on the mock world, from the card popup: the
 * duplicate dialog with its choices, the Move dialog, and a page of Documents
 * that is linked to the item and unlinked again.
 */
const persona = process.env.VITE_MOCK_PERSONA ?? "owner";
const scenario = process.env.VITE_MOCK_STATE ?? "default";
const faults = process.env.VITE_MOCK_FAULTS ?? "";
const ERP_142 = "Chuyển dữ liệu khách hàng từ hệ thống cũ sang ERP";

test.describe("Item actions (owner)", () => {
  test.skip(
    persona !== "owner" || scenario !== "default" || faults !== "",
    "Needs the default owner world without faults",
  );
  test.use({ viewport: { width: 1440, height: 900 } });

  test("the menu opens the duplicate dialog with comments and history locked", async ({
    page,
  }) => {
    const popup = await openItem(page, "mock-erp-item-142", ERP_142);
    await popup.getByRole("button", { name: "Thao tác trên thẻ" }).click();
    await page.getByRole("menuitem", { name: /^Nhân bản/ }).click();
    const dialog = page.getByRole("dialog", { name: "Nhân bản việc" });
    await expect(dialog).toBeVisible();
    for (const name of [/^Bình luận/, /^Lịch sử/])
      await expect(dialog.getByRole("checkbox", { name })).toHaveAttribute(
        "aria-disabled",
        "true",
      );
    await dialog.getByRole("button", { name: "Nhân bản" }).click();
    await expect(dialog).toBeHidden();
  });

  test("the menu opens Move with the boards the person can use", async ({
    page,
  }) => {
    const popup = await openItem(page, "mock-erp-item-142", ERP_142);
    await popup.getByRole("button", { name: "Thao tác trên thẻ" }).click();
    await page.getByRole("menuitem", { name: /^Chuyển board/ }).click();
    const dialog = page.getByRole("dialog", { name: /sang board khác/ });
    await expect(dialog).toBeVisible();
    await expect(dialog.getByRole("option").first()).toBeVisible();
    await page.keyboard.press("Escape");
    await expect(dialog).toBeHidden();
    // Escape closed the dialog only.
    await expect(popup).toBeVisible();
  });

  test("linked docs: link a page, then unlink it after confirming", async ({
    page,
  }) => {
    const popup = await openItem(page, "mock-erp-item-142", ERP_142);
    const pages = popup.getByRole("list", { name: "Tài liệu liên kết" });
    await expect(pages).toHaveCount(0);

    await popup.getByRole("button", { name: "Thêm đính kèm" }).click();
    const panel = page.getByRole("dialog", { name: "Đính kèm" });
    await panel
      .getByRole("textbox", { name: "Dán liên kết hoặc tìm trang, công việc" })
      .fill("Kế hoạch chuyển đổi");
    await panel.getByRole("button", { name: /Kế hoạch chuyển đổi/ }).click();
    await expect(pages.getByRole("listitem")).toHaveCount(1);

    await pages.getByRole("button", { name: /^Tuỳ chọn/ }).click();
    await page.getByRole("menuitem", { name: "Gỡ khỏi thẻ" }).click();
    const confirm = page.getByRole("button", {
      name: "Gỡ liên kết",
      exact: true,
    });
    await expect(confirm).toBeVisible();
    // Still linked until it is confirmed (the question hides the popup behind it from roles).
    await expect(
      page
        .getByRole("list", { name: "Tài liệu liên kết", includeHidden: true })
        .getByRole("listitem", { includeHidden: true }),
    ).toHaveCount(1);
    await confirm.click();
    await expect(pages).toHaveCount(0);
  });
});
