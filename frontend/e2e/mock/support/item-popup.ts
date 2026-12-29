import { expect, test, type Locator, type Page } from "@playwright/test";

export const ERP_BOARD =
  "/workspaces/mock-workspace-primary/boards/mock-board-erp";
/** The fixtures' own moment. */
const NOW = new Date("2026-10-12T10:40:00+07:00");

/** Opens an address in Vietnamese at the fixtures' moment. */
export async function openInVietnamese(page: Page, path: string) {
  await page.clock.setFixedTime(NOW);
  await page.addInitScript(() => {
    try {
      window.localStorage.setItem("notrelix-locale", "vi");
    } catch {
      // Private mode: the default locale applies.
    }
  });
  await page.goto(path);
}

/** Follows an item's link, as a person does from a message or a bookmark: the board opens with the item in the popup. */
export async function openItem(
  page: Page,
  itemId: string,
  title: string | RegExp,
): Promise<Locator> {
  // A cold start on a busy machine takes longer than any step after it: the first page load gets a minute of its own.
  test.setTimeout(90_000);
  await openInVietnamese(page, `${ERP_BOARD}/items/${itemId}`);
  const popup = page.getByRole("dialog", { name: title });
  await expect(popup.getByRole("textbox", { name: "Tên thẻ" })).toBeVisible({
    timeout: 60_000,
  });
  return popup;
}
