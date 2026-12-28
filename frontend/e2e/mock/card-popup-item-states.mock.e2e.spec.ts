import { expect, test } from "@playwright/test";
import { closeSync, openSync, ftruncateSync, mkdtempSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { ERP_BOARD, openInVietnamese, openItem } from "./support/item-popup";

/**
 * The card popup in the states an item can be in, on the mock world: not there,
 * new with nothing on it, done, archived and very long; and its people, dates,
 * mention and file controls. Moving to another status, also when it is refused
 * or the network is gone, lives in `card-popup-move.mock.e2e.spec.ts`.
 */
const persona = process.env.VITE_MOCK_PERSONA ?? "owner";
const scenario = process.env.VITE_MOCK_STATE ?? "default";
const faults = process.env.VITE_MOCK_FAULTS ?? "";
const ERP_142 = "Chuyển dữ liệu khách hàng từ hệ thống cũ sang ERP";

test.describe("Item states in the card popup (owner)", () => {
  test.skip(
    persona !== "owner" || scenario !== "default" || faults !== "",
    "Needs the default owner world without faults",
  );
  test.use({ viewport: { width: 1440, height: 900 } });

  test("an item that is not there says so, tells nothing about it and leads back to the board", async ({
    page,
  }) => {
    await openInVietnamese(page, `${ERP_BOARD}/items/ERP-171`);
    const popup = page.getByRole("dialog");
    await expect(
      popup.getByText("Thẻ không còn, hoặc bạn không còn quyền xem"),
    ).toBeVisible();
    await expect(popup).not.toContainText("ERP-171");
    await popup.getByRole("button", { name: "Về board" }).click();
    await expect(page.getByRole("dialog")).toHaveCount(0);
    await expect(page).toHaveURL(new RegExp(`${ERP_BOARD}(\\?|$)`));
  });

  test("a new item says what to do next and always offers its dates", async ({
    page,
  }) => {
    const popup = await openItem(
      page,
      "mock-erp-item-154",
      /Kiểm tra quyền xem báo cáo thuế/,
    );
    await expect(popup.getByText("Thêm mô tả…", { exact: true })).toBeVisible();
    // Sub-items: no empty block; the "Thêm" menu offers a way to add one.
    await expect(popup.getByText("Việc con", { exact: true })).toHaveCount(0);
    await popup.getByRole("button", { name: "Ngày", exact: true }).click();
    await expect(page.getByRole("grid", { name: "Ngày" })).toBeVisible();
    await page.keyboard.press("Escape");
    await popup
      .getByRole("button", { name: "Thêm", exact: true })
      .first()
      .click();
    await expect(
      page.getByRole("dialog", { name: "Thêm vào thẻ" }).getByText("Việc con"),
    ).toBeVisible();
  });

  test("a done item says so and goes back to the status it had when it is reopened", async ({
    page,
  }) => {
    const popup = await openItem(page, "mock-erp-item-131", /./);
    const reopen = popup.getByRole("checkbox", { name: "Mở lại thẻ" });
    await expect(reopen).toHaveAttribute("aria-checked", "true");
    await expect(
      popup.getByRole("button", { name: "Hoàn thành", exact: true }),
    ).toBeVisible();
    await reopen.click();
    await expect(
      popup.getByRole("checkbox", { name: "Đánh dấu hoàn thành" }),
    ).toHaveAttribute("aria-checked", "false");
    await expect(
      popup.getByRole("button", { name: "Hoàn thành", exact: true }),
    ).toHaveCount(0);
  });

  test("an archived item is read-only and comes back with Bỏ lưu trữ", async ({
    page,
  }) => {
    const popup = await openItem(page, "mock-erp-item-118", /./);
    await expect(popup.getByText(/đã lưu trữ/i).first()).toBeVisible();
    await expect(popup.getByText(/^Thẻ ở chế độ chỉ xem/)).toBeVisible();
    await expect(
      popup
        .getByText("Thẻ đã lưu trữ nên bình luận đã đóng")
        .filter({ visible: true }),
    ).toHaveCount(1);
    const title = popup.getByRole("textbox", { name: "Tên thẻ" });
    await expect(title).toHaveAttribute("readonly", "");
    await expect(
      popup.getByRole("button", { name: "Viết bình luận…" }),
    ).toHaveCount(0);
    const vote = popup.getByRole("button", { name: "Bình chọn", exact: true });
    await expect(vote).toBeDisabled();

    await popup.getByRole("button", { name: "Thao tác trên thẻ" }).click();
    // What the server refuses on an archived item says what to do first.
    for (const locked of ["Theo dõi thẻ", "Nhân bản…", "Chuyển board…"])
      await expect(
        page.getByRole("menuitem", { name: `${locked} Bỏ lưu trữ trước` }),
      ).toBeDisabled();
    await page
      .getByRole("menuitem", { name: "Bỏ lưu trữ", exact: true })
      .click();
    await expect(popup.getByText(/^Thẻ ở chế độ chỉ xem/)).toHaveCount(0);
    await expect(title).not.toHaveAttribute("readonly", "");
    await expect(vote).toBeEnabled();
    await expect(
      popup.getByRole("button", { name: "Viết bình luận…" }),
    ).toBeVisible();
  });

  test("a long item lists all its sub-items and scrolls inside the popup", async ({
    page,
  }) => {
    const popup = await openItem(page, "mock-erp-item-160", /./);
    const children = popup
      .getByRole("region", { name: "Liên kết và phụ thuộc" })
      .getByText(/^ERP-160\.\d+$/);
    await expect(children).toHaveCount(48);
    await children.last().scrollIntoViewIfNeeded();
    await expect(children.last()).toBeInViewport();
    // The close button stays where it is.
    await expect(
      popup.getByRole("button", { name: "Đóng", exact: true }),
    ).toBeInViewport();
  });

  test("Assignee: the people of the board, and nobody from outside it", async ({
    page,
  }) => {
    const popup = await openItem(page, "mock-erp-item-142", ERP_142);
    await popup.getByRole("button", { name: /^Người làm:/ }).click();
    const panel = page.getByRole("dialog", { name: "Người làm" });
    await expect(
      panel.getByRole("list", { name: "Đã giao" }).getByText("Trần Minh Quân"),
    ).toBeVisible();
    const search = panel.getByRole("textbox", { name: "Tìm thành viên" });
    await search.fill("Ngọc Anh");
    await expect(
      panel.getByRole("button", { name: "Giao cho Phan Ngọc Anh" }),
    ).toBeVisible();
    // Jordan Lee is in the workspace and not on the board; Đỗ Khánh Linh may only comment on it.
    for (const outside of ["Jordan", "Đỗ Khánh Linh"]) {
      await search.fill(outside);
      await expect(
        panel.getByText(`Không có thành viên nào khớp “${outside}”.`),
      ).toBeVisible();
    }
  });

  test("Due: the month with the day it is due, and another day", async ({
    page,
  }) => {
    const popup = await openItem(page, "mock-erp-item-142", ERP_142);
    await popup.getByRole("button", { name: /^01\/10 – 10\/10/ }).click();
    await expect(page.getByText("Tháng 10, 2026")).toBeVisible();
    // The first and the last day of the span from the start date.
    await expect(page.getByRole("gridcell", { selected: true })).toHaveText([
      "1",
      "10",
    ]);
    await page.getByRole("gridcell", { name: "13 tháng 10 2026" }).click();
    await page.getByRole("button", { name: "Lưu", exact: true }).click();
    await expect(
      popup.getByRole("button", { name: /^01\/10 – 13\/10/ }),
    ).toBeVisible();
  });

  test("@ suggests only people who can see the board: someone outside it is not offered", async ({
    page,
  }) => {
    const popup = await openItem(page, "mock-erp-item-142", ERP_142);
    await popup.getByRole("button", { name: "Viết bình luận…" }).click();
    const field = popup.getByRole("textbox", { name: "Viết bình luận" });
    await field.pressSequentially("Chị @Tr");
    await expect(
      page.getByRole("option", { name: /Trần Minh Quân/ }),
    ).toBeVisible();
    await field.fill("");
    // Jordan Lee is in the workspace and cannot see this board: a mention would not reach them.
    await field.pressSequentially("Chị @Jo");
    await expect(field).toHaveValue("Chị @Jo");
    await expect(page.getByRole("option", { name: /Jordan/ })).toHaveCount(0);
  });

  test("files: one over the limit is refused with the reason, the other is sent", async ({
    page,
  }) => {
    const directory = mkdtempSync(join(tmpdir(), "notrelix-upload-"));
    const big = join(directory, "du-lieu-goc-48k.zip");
    const fd = openSync(big, "w");
    ftruncateSync(fd, 101 * 1024 * 1024);
    closeSync(fd);
    const popup = await openItem(page, "mock-erp-item-142", ERP_142);
    const files = popup.getByRole("region", { name: "Đính kèm" });
    const add = files.getByRole("button", { name: "Thêm đính kèm" });
    const input = page
      .getByRole("dialog", { name: "Đính kèm" })
      .locator('input[type="file"]');
    await add.click();
    await input.setInputFiles(big);
    await page.keyboard.press("Escape");
    const row = files
      .getByRole("listitem")
      .filter({ hasText: "du-lieu-goc-48k.zip" });
    await expect(row.getByRole("alert")).toContainText(
      "Vượt giới hạn 100 MB mỗi tệp",
    );
    await row
      .getByRole("button", { name: "Huỷ tải lên du-lieu-goc-48k.zip" })
      .click();
    await expect(row).toHaveCount(0);

    await add.click();
    await input.setInputFiles({
      name: "loi-gop-trung.png",
      mimeType: "image/png",
      buffer: Buffer.alloc(840 * 1024, 2),
    });
    await expect(files.getByText("loi-gop-trung.png")).toBeVisible();
  });
});

test.describe("Item states in the card popup (commenter)", () => {
  test.skip(persona !== "commenter", "Needs the commenter persona");
  test.use({ viewport: { width: 1440, height: 900 } });

  test("someone who cannot edit cannot reopen or restore", async ({ page }) => {
    const done = await openItem(page, "mock-erp-item-131", /./);
    await expect(
      done.getByRole("checkbox", { name: "Mở lại thẻ" }),
    ).toBeDisabled();
    const archived = await openItem(page, "mock-erp-item-118", /./);
    await expect(archived.getByText(/chỉ xem/i).first()).toBeVisible();
    await archived.getByRole("button", { name: "Thao tác trên thẻ" }).click();
    // The entry stays, disabled, and says why.
    await expect(
      page.getByRole("menuitem", { name: /^Bỏ lưu trữ/ }),
    ).toHaveAttribute("aria-disabled", "true");
  });
});
