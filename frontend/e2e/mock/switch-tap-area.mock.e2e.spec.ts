import { expect, test, type Locator, type Page } from "@playwright/test";

/**
 * A switch is drawn 18 to 20 px high and takes a tap on 44 px. Each one here is tapped with a finger near the upper
 * and the lower edge of that area, and must switch both times.
 */
const persona = process.env.VITE_MOCK_PERSONA ?? "owner";
const scenario = process.env.VITE_MOCK_STATE ?? "default";
const faults = process.env.VITE_MOCK_FAULTS ?? "";
const WORKSPACE = "/workspaces/mock-workspace-primary";
const BOARD = `${WORKSPACE}/boards/mock-board-erp`;
/** One pixel inside half of 44 px. */
const EDGE = 21;

async function tapsAtBothEdges(page: Page, control: Locator) {
  await expect(control).toBeEnabled();
  for (const side of [-EDGE, EDGE]) {
    const before = await control.getAttribute("aria-checked");
    await control.evaluate((element) =>
      element.scrollIntoView({ block: "center", behavior: "instant" }),
    );
    const box = (await control.boundingBox())!;
    await page.touchscreen.tap(
      box.x + Math.min(box.width / 2, 15),
      box.y + box.height / 2 + side,
    );
    await expect(control, `a tap ${side} px from the centre`).toHaveAttribute(
      "aria-checked",
      before === "true" ? "false" : "true",
    );
    await expect(control).toBeEnabled();
  }
}

test.describe("A switch on a phone", () => {
  test.skip(
    persona !== "owner" || scenario !== "default" || faults !== "",
    "Needs the default owner world without faults",
  );
  test.use({ viewport: { width: 390, height: 844 }, hasTouch: true });
  test.beforeEach(async ({ page }) => {
    await page.addInitScript(() => {
      try {
        window.localStorage.setItem("notrelix-locale", "vi");
      } catch {
        // Private mode: the default locale applies.
      }
    });
  });

  test("the account pages", async ({ page }) => {
    await page.goto(`${WORKSPACE}/account/security`);
    await tapsAtBothEdges(
      page,
      page.locator("main").getByRole("switch").first(),
    );
  });

  test("the public links of a workspace", async ({ page }) => {
    await page.goto(`${WORKSPACE}/security`);
    await tapsAtBothEdges(
      page,
      page.getByRole("switch", {
        name: "Cho phép liên kết công khai của trang",
      }),
    );
  });

  test("the fields shown on a card", async ({ page }) => {
    await page.goto(`${BOARD}/items/mock-erp-item-142`);
    await page
      .getByRole("button", { name: "Trường hiển thị trên thẻ" })
      .click();
    // A field that is switched off moves to the other list, so its switch is followed by name.
    await tapsAtBothEdges(
      page,
      page
        .getByRole("dialog")
        .getByRole("switch", { name: /Sẵn sàng bàn giao/ }),
    );
  });

  test("the comparison of two page versions", async ({ page }) => {
    await page.goto(`${WORKSPACE}/docs/mock-doc-invoice-process`);
    await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
    await page.keyboard.press("ControlOrMeta+Alt+Shift+KeyH");
    await page.getByRole("button", { name: "So sánh", exact: true }).click();
    const versions = page
      .getByRole("region", { name: "Lịch sử phiên bản" })
      .getByRole("checkbox");
    // The two newest versions have the same content; with no difference there is no switch.
    await versions.nth(0).click();
    await versions.nth(2).click();
    await page
      .getByRole("button", { name: "So sánh", exact: true })
      .last()
      .click();
    await tapsAtBothEdges(
      page,
      page.getByRole("switch", { name: "Chỉ chỗ đổi" }),
    );
  });
});
