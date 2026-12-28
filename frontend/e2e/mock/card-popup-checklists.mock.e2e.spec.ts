import { expect, test, type Locator } from "@playwright/test";
import { openItem } from "./support/item-popup";

/**
 * Checklists of an item in the card popup, on the mock world: a list, items
 * added with Enter, ticking, progress, editing in place, delete with undo,
 * converting an item to a sub-item, the place of the section and the read-only
 * view of a viewer. ERP-142 starts without a checklist.
 */
const persona = process.env.VITE_MOCK_PERSONA ?? "owner";
const scenario = process.env.VITE_MOCK_STATE ?? "default";
const faults = process.env.VITE_MOCK_FAULTS ?? "";
const ERP_142 = "Chuyển dữ liệu khách hàng từ hệ thống cũ sang ERP";

/** Adds a list; its first item box opens by itself. */
async function addList(popup: Locator, name: string) {
  const page = popup.page();
  await popup.getByRole("button", { name: "Checklist", exact: true }).click();
  const title = page.getByRole("textbox", { name: "Tiêu đề" });
  await expect(title).toBeFocused();
  await title.fill(name);
  await title.press("Enter");
  const list = popup.getByRole("region", { name: `Checklist ${name}` });
  await expect(list).toBeVisible();
  const item = list.getByRole("textbox", { name: `Mục mới của ${name}` });
  await expect(item).toBeFocused();
  return { list, item };
}

test.describe("Checklists (owner)", () => {
  test.skip(
    persona !== "owner" || scenario !== "default" || faults !== "",
    "Needs the default owner world without faults",
  );
  test.use({ viewport: { width: 1440, height: 900 } });

  test("add a list and items with Enter, tick, edit, undo a delete", async ({
    page,
  }) => {
    const popup = await openItem(page, "mock-erp-item-142", ERP_142);
    const { list, item } = await addList(popup, "Chuẩn bị go-live");
    for (const text of ["Sao lưu dữ liệu", "Chạy thử UAT", "Báo phòng ban"]) {
      await item.fill(text);
      await item.press("Enter");
      await expect(list.getByText(text, { exact: true })).toBeVisible();
    }
    await item.press("Escape");
    await expect(item).toHaveCount(0);
    // Escape closed the box, not the popup.
    await expect(popup).toBeVisible();

    // Tick with Space on the focused checkbox: one of three is done.
    const box = list.getByRole("checkbox", {
      name: "Đánh dấu xong: Sao lưu dữ liệu",
    });
    await box.focus();
    await box.press("Space");
    await expect(
      list.getByRole("progressbar", { name: "Tiến độ Chuẩn bị go-live" }),
    ).toHaveAttribute("aria-valuenow", "33");
    await expect(
      list.getByRole("checkbox", { name: "Bỏ đánh dấu: Sao lưu dữ liệu" }),
    ).toHaveAttribute("aria-checked", "true");

    // Edit in place: Enter saves.
    await list.getByText("Chạy thử UAT", { exact: true }).dblclick();
    const edit = list.getByRole("textbox", { name: "Sửa mục" });
    await edit.fill("Chạy thử UAT vòng 2");
    await edit.press("Enter");
    await expect(list.getByText("Chạy thử UAT vòng 2")).toBeVisible();

    // Delete, then take it back.
    await list.getByText("Báo phòng ban").hover();
    await list.getByRole("button", { name: "Xoá mục: Báo phòng ban" }).click();
    await expect(list.getByText("Báo phòng ban")).toHaveCount(0);
    await popup.getByRole("button", { name: "Hoàn tác" }).click();
    await expect(list.getByText("Báo phòng ban")).toBeVisible();
  });

  test("convert an item to a sub-item", async ({ page }) => {
    const popup = await openItem(page, "mock-erp-item-142", ERP_142);
    const { list, item } = await addList(popup, "Việc cần tách");
    await item.fill("Dọn dữ liệu trùng");
    await item.press("Enter");
    await expect(list.getByText("Dọn dữ liệu trùng")).toBeVisible();
    await item.press("Escape");

    await list.getByText("Dọn dữ liệu trùng").hover();
    await list
      .getByRole("button", { name: "Chuyển thành thẻ: Dọn dữ liệu trùng" })
      .click();
    await expect(list.getByText("Dọn dữ liệu trùng")).toHaveCount(0);
    await expect(
      popup
        .getByRole("region", { name: "Liên kết và phụ thuộc" })
        .getByText("Dọn dữ liệu trùng"),
    ).toBeVisible();
  });

  test("a list sits between the description and the links", async ({
    page,
  }) => {
    const popup = await openItem(page, "mock-erp-item-142", ERP_142);
    await addList(popup, "Trong thẻ");
    const sections = await popup
      .getByRole("region")
      .evaluateAll((all) => all.map((one) => one.getAttribute("aria-label")));
    const at = (name: string) => sections.indexOf(name);
    expect(at("Mô tả")).toBeGreaterThanOrEqual(0);
    expect(at("Checklist Trong thẻ")).toBeGreaterThan(at("Mô tả"));
    expect(at("Liên kết và phụ thuộc")).toBeGreaterThan(
      at("Checklist Trong thẻ"),
    );
  });
});

test.describe("Checklists (viewer)", () => {
  test.skip(
    persona !== "viewer" || scenario !== "default",
    "Needs the default viewer scenario",
  );
  test.use({ viewport: { width: 1440, height: 900 } });

  test("read-only: no way to add a list", async ({ page }) => {
    const popup = await openItem(page, "mock-erp-item-142", ERP_142);
    await expect(popup.getByText("Bạn chỉ có quyền xem thẻ này")).toBeVisible();
    await expect(
      popup.getByRole("button", { name: "Checklist", exact: true }),
    ).toHaveCount(0);
  });
});
