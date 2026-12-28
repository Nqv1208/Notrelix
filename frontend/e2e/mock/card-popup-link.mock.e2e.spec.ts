import { expect, test } from "@playwright/test";
import { ERP_BOARD, openItem } from "./support/item-popup";

/**
 * An item's link on the mock world: it opens the board with the item in the
 * popup, and closing the popup leaves the person on that board.
 */
const persona = process.env.VITE_MOCK_PERSONA ?? "owner";
const scenario = process.env.VITE_MOCK_STATE ?? "default";
const ERP_142 = "Chuyển dữ liệu khách hàng từ hệ thống cũ sang ERP";

test.describe("An item's link", () => {
  test.use({ viewport: { width: 1440, height: 900 } });
  test.skip(
    persona !== "owner" || scenario !== "default",
    "Needs the default owner scenario",
  );

  test("opens the board with the item, and closing it leaves the board", async ({
    page,
  }) => {
    const errors: string[] = [];
    page.on("pageerror", (error) => errors.push(error.message));
    page.on("console", (message) => {
      if (message.text().includes("MockUnhandledOperationError"))
        errors.push(message.text());
    });
    const popup = await openItem(page, "mock-erp-item-142", ERP_142);
    await expect(page).toHaveURL(
      /\/boards\/mock-board-erp\?.*item=mock-erp-item-142/,
    );
    await expect(popup.getByRole("textbox", { name: "Tên thẻ" })).toHaveValue(
      ERP_142,
    );

    await popup.getByRole("button", { name: "Đóng", exact: true }).click();
    await expect(page.getByRole("dialog")).toHaveCount(0);
    await expect(page).toHaveURL(new RegExp(`${ERP_BOARD}(\\?|$)`));
    await expect(page).not.toHaveURL(/item=/);
    // The board the item belongs to is on the screen, and marked in the sidebar.
    await expect(
      page.getByRole("heading", { level: 1, name: "Triển khai ERP Q4" }),
    ).toBeVisible();
    await expect(
      page.getByRole("treeitem", { name: "Triển khai ERP Q4", selected: true }),
    ).toBeVisible();
    expect(errors).toEqual([]);
  });

  test("a comment written there is on the item", async ({ page }) => {
    const popup = await openItem(page, "mock-erp-item-142", ERP_142);
    const column = popup.getByRole("complementary", {
      name: "Bình luận và hoạt động",
    });
    await column.getByRole("button", { name: "Viết bình luận…" }).click();
    await column
      .getByRole("textbox", { name: "Viết bình luận" })
      .fill("Đã nhận file đối chiếu");
    await column
      .getByRole("button", { name: "Bình luận", exact: true })
      .click();
    await expect(column.getByText("Đã nhận file đối chiếu")).toBeVisible();
  });
});
