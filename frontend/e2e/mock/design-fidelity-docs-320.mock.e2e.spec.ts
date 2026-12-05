import { expect, test, type Page } from "@playwright/test";

/**
 * The 320 px document page against the October 2026 board `Final-Docs-2-320`
 * (UC-DCT-H07, decision 75), light and dark. The numbers come from the box
 * dump of the board rendered with `render.py` at width 320 (`getBoundingClientRect`
 * of each element, relative to the main area's top-left): header 320x52 with
 * Back x6, Comments x224 and More x270 (44x44 at y3.5), the save line y52 high 33,
 * the menu row y85 high 44, the tool row y129 high 52 with 44 px buttons and the
 * paragraph-style select at x157, 132x44. Tolerance is 1 px.
 *
 * Also: no horizontal page scroll at 320 and 390, every control of the header,
 * menu row and tool row at least 44 px, the More sheet (Share, Approve, Contents,
 * History) and the side panel sheet reaching Links, Contents and Comments.
 */
const DOC = "/workspaces/mock-workspace-primary/docs/mock-doc-invoice-process";
const NOW = new Date("2026-10-12T10:40:00+07:00");
const THEME_KEY = "notrelix-theme-mode";

type Key = "x" | "y" | "w" | "h";
interface Entry {
  readonly name: string;
  readonly at: string;
  readonly box: readonly [number, number, number, number];
  readonly keys: string;
}

// prettier-ignore
const BOARD: readonly Entry[] = [
  { name: "header", at: "#workspace-main header", box: [0, 0, 320, 52], keys: "xywh" }, // .tb2
  { name: "back", at: "#workspace-main header button[aria-label=\"Quay lại Tài liệu\"]", box: [6, 3.5, 44, 44], keys: "xywh" }, // .tb2 .ib@0
  { name: "comments", at: "#workspace-main header button[aria-label^=\"Bình luận\"]", box: [224, 3.5, 44, 44], keys: "xywh" }, // .tb2 .ib@1
  { name: "more", at: "#workspace-main header button[aria-label=\"Thêm tuỳ chọn\"]", box: [270, 3.5, 44, 44], keys: "xywh" }, // .tb2 .ib@2
  { name: "saveLine", at: "#workspace-main header + div", box: [0, 52, 320, 33], keys: "xywh" }, // .metaln
  { name: "tbar", at: "#workspace-main div:has(> div > [role=menubar])", box: [0, 85, 320, 97], keys: "xywh" }, // .tbar
  { name: "menus", at: "#workspace-main [role=menubar]", box: [0, 85, 320, 44], keys: "xywh" }, // .menus
  { name: "menuFile", at: "#workspace-main [role=menubar] button@0", box: [8, 85, 48.8, 44], keys: "xywh" }, // .menus button@0
  { name: "menuTools", at: "#workspace-main [role=menubar] button@5", box: [340.7, 85, 77, 44], keys: "xywh" }, // .menus button@5 (scrolled out, 320 wide row)
  { name: "tools", at: "#workspace-main [role=toolbar]", box: [0, 129, 320, 52], keys: "xywh" }, // .tools
  { name: "tbUndo", at: "#workspace-main [role=toolbar] button[aria-label^=\"Hoàn tác\"]", box: [8, 133, 44, 44], keys: "xywh" }, // .tools .tb@0
  { name: "selStyle", at: "#workspace-main [role=toolbar] [aria-label=\"Kiểu đoạn\"]", box: [157, 133, 132, 44], keys: "xywh" }, // .tb.sel.st2
];

function locate(page: Page, selector: string) {
  const match = /^(.*)@(\d+)$/.exec(selector);
  return match
    ? page.locator(match[1] as string).nth(Number(match[2]))
    : page.locator(selector);
}

async function openDoc(page: Page, width: number, dark: boolean) {
  await page.setViewportSize({ width, height: 800 });
  await page.clock.setFixedTime(NOW);
  await page.addInitScript(
    ({ isDark, themeKey }) => {
      try {
        window.localStorage.setItem("notrelix-locale", "vi");
        if (isDark) window.localStorage.setItem(themeKey, "dark");
      } catch {
        // Private mode: the defaults apply.
      }
    },
    { isDark: dark, themeKey: THEME_KEY },
  );
  await page.goto(DOC);
  await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
  await expect(page.getByRole("toolbar")).toBeVisible();
  await page.evaluate(() => document.fonts.ready);
}

async function mainOrigin(page: Page) {
  const box = await page.locator("#workspace-main").boundingBox();
  if (!box) throw new Error("main area has no box");
  return box;
}

async function noPageScroll(page: Page) {
  const { scroll, inner } = await page.evaluate(() => ({
    scroll: Math.max(
      document.documentElement.scrollWidth,
      document.body.scrollWidth,
    ),
    inner: window.innerWidth,
  }));
  expect(scroll, "page scroll width").toBeLessThanOrEqual(inner);
}

for (const dark of [false, true]) {
  const mode = dark ? "dark" : "light";

  test.describe(`Final-Docs-2-320 ${mode}`, () => {
    test("header, save line, menu row, tool row and paragraph select match the board within 1 px", async ({
      page,
    }) => {
      await openDoc(page, 320, dark);
      const origin = await mainOrigin(page);
      const off: string[] = [];
      for (const entry of BOARD) {
        const locator = locate(page, entry.at);
        await expect(locator, `${entry.name} exists`).toHaveCount(1);
        const box = await locator.boundingBox();
        if (!box) throw new Error(`${entry.name} has no box`);
        const actual = {
          x: box.x - origin.x,
          y: box.y - origin.y,
          w: box.width,
          h: box.height,
        };
        const expected = {
          x: entry.box[0],
          y: entry.box[1],
          w: entry.box[2],
          h: entry.box[3],
        };
        for (const key of entry.keys.split("") as Key[]) {
          if (Math.abs(actual[key] - expected[key]) > 1.01) {
            off.push(
              `${entry.name}.${key}: ${actual[key].toFixed(1)} vs ${expected[key]}`,
            );
          }
        }
      }
      expect(off, "boxes that differ from the board").toEqual([]);
    });

    for (const width of [320, 390]) {
      test(`${width}: no horizontal page scroll and every control of the header, menu row and tool row is at least 44 px`, async ({
        page,
      }) => {
        await openDoc(page, width, dark);
        await noPageScroll(page);
        const small = await page.evaluate(() => {
          const controls = document.querySelectorAll<HTMLElement>(
            "#workspace-main header button, #workspace-main header a, #workspace-main [role=menubar] button, #workspace-main [role=toolbar] button, #workspace-main [role=toolbar] [role=combobox]",
          );
          return Array.from(controls)
            .map((element) => {
              const box = element.getBoundingClientRect();
              return {
                name:
                  element.getAttribute("aria-label") ??
                  element.textContent?.trim() ??
                  element.tagName,
                w: box.width,
                h: box.height,
              };
            })
            .filter((control) => control.w < 43.99 || control.h < 43.99);
        });
        expect(small, "controls under 44 px").toEqual([]);
      });
    }

    test("the menu row and tool row scroll sideways and do not wrap", async ({
      page,
    }) => {
      await openDoc(page, 320, dark);
      for (const selector of ["[role=menubar]", "[role=toolbar]"]) {
        const row = page.locator(`#workspace-main ${selector}`);
        const overflow = await row.evaluate((element) => ({
          x: getComputedStyle(element).overflowX,
          scrolls: element.scrollWidth > element.clientWidth,
          wraps: getComputedStyle(element).flexWrap !== "nowrap",
        }));
        expect(overflow, selector).toEqual({
          x: "auto",
          scrolls: true,
          wraps: false,
        });
      }
    });

    test("More opens a sheet under 85% of the screen with Share, Approve, Contents and History as 44 px rows; Escape closes it and focus returns", async ({
      page,
    }) => {
      await openDoc(page, 320, dark);
      const more = page.getByRole("button", { name: "Thêm tuỳ chọn" });
      await more.click();
      const sheet = page.getByRole("dialog", { name: "Thêm" });
      await expect(sheet).toBeVisible();
      const box = await sheet.boundingBox();
      expect(box?.height ?? 9999).toBeLessThanOrEqual(800 * 0.85 + 0.5);
      expect(box?.width).toBeCloseTo(320, 0);
      for (const name of [
        /^Chia sẻ$/,
        /^Duyệt tài liệu/,
        /^Mục lục$/,
        /^Lịch sử phiên bản$/,
      ]) {
        const row = sheet.getByRole("button", { name });
        await expect(row).toHaveCount(1);
        const rowBox = await row.boundingBox();
        expect(rowBox?.height ?? 0, String(name)).toBeGreaterThanOrEqual(43.99);
      }
      await expect(
        sheet.getByRole("button", { name: /^Duyệt tài liệu/ }),
      ).toHaveAttribute("aria-disabled", "true");
      await expect(sheet).toContainText("Duyệt tài liệu chưa khả dụng.");
      await page.keyboard.press("Escape");
      await expect(sheet).toBeHidden();
      await expect(more).toBeFocused();
      await noPageScroll(page);
    });

    test("the More sheet reaches Contents, History and Share", async ({
      page,
    }) => {
      await openDoc(page, 320, dark);
      const more = page.getByRole("button", { name: "Thêm tuỳ chọn" });

      await more.click();
      await page.getByRole("button", { name: /^Mục lục$/ }).click();
      await expect(page.getByRole("tab", { name: "Mục lục" })).toHaveAttribute(
        "aria-selected",
        "true",
      );

      await more.click();
      await page.getByRole("button", { name: /^Chia sẻ$/ }).click();
      await expect(page.getByRole("dialog", { name: /Chia sẻ/ })).toBeVisible();
      await page.keyboard.press("Escape");

      await more.click();
      await page.getByRole("button", { name: /^Lịch sử phiên bản$/ }).click();
      await expect(
        page.getByRole("heading", { name: "Lịch sử phiên bản" }),
      ).toBeVisible();
    });

    test("the side panel is a bottom sheet under 85% that reaches Links, Contents and Comments", async ({
      page,
    }) => {
      await openDoc(page, 320, dark);
      const panel = page.getByRole("complementary");
      await expect(panel).toHaveCount(0);
      await page
        .locator("#workspace-main header")
        .getByRole("button", { name: /^Bình luận/ })
        .click();
      await expect(panel).toBeVisible();
      const box = await panel.boundingBox();
      expect(box?.height ?? 9999).toBeLessThanOrEqual(800 * 0.85 + 0.5);
      expect(box?.width).toBeCloseTo(320, 0);
      expect((box?.y ?? 0) + (box?.height ?? 0)).toBeCloseTo(800, 0);
      for (const [name, tab] of [
        [/^Liên kết/, "Liên kết"],
        [/^Mục lục$/, "Mục lục"],
        [/^Bình luận/, "Bình luận"],
      ] as const) {
        const handle = panel.getByRole("tab", { name });
        await expect(handle, tab).toBeVisible();
        const handleBox = await handle.boundingBox();
        expect(handleBox?.height ?? 0, tab).toBeGreaterThanOrEqual(43.99);
        await handle.click();
        await expect(handle).toHaveAttribute("aria-selected", "true");
        await expect(panel.getByRole("tabpanel")).toBeVisible();
      }
      await noPageScroll(page);
    });
  });
}
