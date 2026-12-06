import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page } from "@playwright/test";

/**
 * The Inbox and My work at 390 px, light and dark, in Vietnamese. The Inbox is a list page and a pushed reading
 * page (list -> read -> Back keeps the row), never both; neither page scrolls sideways, every time is inside the
 * viewport, every control is a 44 px target and axe finds nothing serious. The geometry of the reading page and
 * of a row is the Mobile canvas's (`Inbox-Read`, `Inbox`), measured in px from the artboard render. My work: the
 * row menu is a sheet whose "Đánh dấu xong" can be reached, and a row of the "no due date" group says nothing
 * about it. `WM_SHOTS_DIR` writes a screenshot of each state for review.
 */
const persona = process.env.VITE_MOCK_PERSONA ?? "owner";
const scenario = process.env.VITE_MOCK_STATE ?? "default";
const faults = process.env.VITE_MOCK_FAULTS ?? "";
const shots = process.env.WM_SHOTS_DIR ?? "";
const WORKSPACE = "/workspaces/mock-workspace-primary";
const NOW = new Date("2026-10-12T10:40:00+07:00");

test.skip(
  persona !== "owner" || scenario !== "default" || faults !== "",
  "Assertions need the default owner world",
);

async function open(page: Page, route: string, dark: boolean) {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.clock.setFixedTime(NOW);
  await page.addInitScript(
    (mode) => {
      try {
        window.localStorage.setItem("notrelix-locale", "vi");
        window.localStorage.setItem("notrelix-theme-mode", mode);
      } catch {
        // Private mode: the defaults apply.
      }
    },
    dark ? "dark" : "light",
  );
  await page.goto(`${WORKSPACE}/${route}`);
}

const overflow = (page: Page) =>
  page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth);

const serious = async (page: Page) =>
  (await new AxeBuilder({ page }).analyze()).violations.filter((violation) =>
    ["serious", "critical"].includes(violation.impact ?? ""),
  );

const shot = async (page: Page, name: string, dark: boolean) => {
  if (shots)
    await page.screenshot({
      path: `${shots}/${name}-390${dark ? "-dark" : ""}.png`,
    });
};

/** Every visible control of `scope` is at least 44 px high and wide (a text link inside a sentence is not one). */
async function expectTargets(page: Page, scope: string, label: string) {
  const bad = await page.evaluate((selector) => {
    const root = document.querySelector(selector);
    if (!root) return ["no scope"];
    return [
      ...root.querySelectorAll(
        "button, a[href], [role=tab], [role=checkbox], select, input:not([type=hidden])",
      ),
    ]
      .filter((element) => element.getClientRects().length > 0)
      .filter((element) => {
        const box = element.getBoundingClientRect();
        return box.height < 43.5 || box.width < 43.5;
      })
      .map(
        (element) =>
          `${element.getAttribute("aria-label") ?? element.textContent?.slice(0, 20)} ${Math.round(element.getBoundingClientRect().width)}x${Math.round(element.getBoundingClientRect().height)}`,
      );
  }, scope);
  expect(bad, `${label}: controls under 44 px`).toEqual([]);
}

async function box(page: Page, selector: string, index = 0) {
  const result = await page.locator(selector).nth(index).boundingBox();
  expect(result, selector).not.toBeNull();
  return result!;
}

function near(
  got: { x: number; y: number; width: number; height: number },
  want: [number, number, number, number],
  label: string,
  /** The axes compared: a text's width is the font's (the artboard render and the app load different files). */
  axes: readonly number[] = [0, 1, 2, 3],
) {
  [got.x, got.y, got.width, got.height].forEach(
    (value, index) =>
      axes.includes(index) &&
      expect
        .soft(
          Math.abs(value - want[index]!),
          `${label}: ${[got.x, got.y, got.width, got.height].map((n) => n.toFixed(1))} vs ${want}`,
        )
        .toBeLessThanOrEqual(1),
  );
}

for (const dark of [false, true]) {
  const mode = dark ? "dark" : "light";
  test.describe(`inbox at 390 px, ${mode}`, () => {
    test("list: inside the page, times in view, 44 px targets, no serious axe violation", async ({
      page,
    }) => {
      await open(page, "inbox", dark);
      await expect(page.locator("[data-f=lbar]")).toBeVisible();
      await page.waitForTimeout(500);
      expect(await overflow(page), "sideways scroll").toBeLessThanOrEqual(0);
      await shot(page, "inbox-list", dark);
      for (const tab of [
        "Cần xử lý",
        "Nhắc tên",
        "Được giao",
        "Đang theo dõi",
        "Tất cả",
      ]) {
        await page.getByRole("tab", { name: new RegExp(`^${tab}`) }).click();
        await page.waitForTimeout(150);
        expect(
          await overflow(page),
          `${tab}: sideways scroll`,
        ).toBeLessThanOrEqual(0);
        const outside = await page.evaluate(() =>
          [...document.querySelectorAll("[data-f=items] time")]
            .filter((time) => {
              const box = time.getBoundingClientRect();
              return box.right > window.innerWidth + 0.5 || box.left < 0;
            })
            .map((time) => time.textContent),
        );
        expect(outside, `${tab}: times outside the viewport`).toEqual([]);
      }
      await page.getByRole("tab", { name: /^Tất cả/ }).click();
      await expectTargets(page, "[data-f=page]", "list");
      expect(await serious(page), "list").toEqual([]);
      // A tab count is the length of the list it opens.
      for (const tab of ["Cần xử lý", "Nhắc tên", "Được giao"]) {
        const name = new RegExp(`^${tab}`);
        const label = await page.getByRole("tab", { name }).textContent();
        const count = Number(/(\d+)$/.exec(label ?? "")?.[1]);
        await page.getByRole("tab", { name }).click();
        await expect(page.locator("[data-f=items] [data-f=it]"))
          .toHaveCount(count)
          .catch(async () => {
            // An empty tab draws its empty state instead of a list.
            expect(count, `${tab}: count of an empty list`).toBe(0);
          });
      }
    });

    test("list -> read -> back: the pushed page has its Back, the list keeps its row", async ({
      page,
    }) => {
      await open(page, "inbox", dark);
      await expect(page.locator("[data-f=lbar]")).toBeVisible();
      await page.getByRole("tab", { name: /^Tất cả/ }).click();
      const list = page.getByRole("region", { name: "Thông báo" });
      const read = page.getByRole("main", { name: "Chi tiết thông báo" });
      await expect(list).toBeVisible();
      await expect(read).toBeHidden();

      const row = page.locator("[data-f=items] [data-f=it]").first();
      const rowId = await row.getAttribute("data-item-id");
      await row.click();
      await expect(read).toBeVisible();
      await expect(list).toBeHidden();
      await page.waitForTimeout(300);
      expect(await overflow(page), "read: sideways scroll").toBeLessThanOrEqual(
        0,
      );
      await shot(page, "inbox-read", dark);
      await expectTargets(page, "[data-f=read]", "read");
      expect(await serious(page), "read").toEqual([]);

      await page.getByRole("button", { name: "Quay lại hộp thư" }).click();
      await expect(list).toBeVisible();
      await expect(read).toBeHidden();
      await expect(
        page.locator(`[data-f=it][data-item-id="${rowId}"]`),
      ).toHaveAttribute("aria-current", "true");
    });

    test("read: snooze is a sheet with 56 px options, More holds the rest", async ({
      page,
    }) => {
      await open(page, "inbox", dark);
      await page.getByRole("tab", { name: /^Tất cả/ }).click();
      await page.locator("[data-f=items] [data-f=it]").first().click();
      await page.getByRole("button", { name: "Nhắc lại sau" }).click();
      const sheet = page.getByRole("dialog", { name: "Nhắc lại sau" });
      await expect(sheet).toBeVisible();
      await page.waitForTimeout(400);
      await shot(page, "inbox-snooze-sheet", dark);
      const heights = await sheet
        .getByRole("button")
        .evaluateAll((buttons) =>
          buttons.map((button) => button.getBoundingClientRect().height),
        );
      expect(heights.length).toBeGreaterThanOrEqual(4);
      for (const height of heights) expect(height).toBeGreaterThanOrEqual(43.5);
      expect(await serious(page), "snooze sheet").toEqual([]);
      await page.keyboard.press("Escape");
      await expect(sheet).toBeHidden();

      await page.getByRole("button", { name: "Thêm tuỳ chọn" }).click();
      const more = page.getByRole("dialog", { name: "Thêm tuỳ chọn" });
      await expect(more).toBeVisible();
      await page.waitForTimeout(400);
      expect(await serious(page), "more sheet").toEqual([]);
      await page.keyboard.press("Escape");
      await expect(more).toBeHidden();
    });

    test("empty list: a sentence and one 44 px button, no icon tile", async ({
      page,
    }) => {
      await open(page, "inbox", dark);
      await expect(page.locator("[data-f=lbar]")).toBeVisible();
      await page.getByRole("tab", { name: /^Được giao/ }).click();
      const empty = page.locator("[data-f=empty]");
      await expect(empty).toBeVisible();
      await expect(page.locator("[data-f=eic]")).toHaveCount(0);
      expect(await overflow(page)).toBeLessThanOrEqual(0);
      await expectTargets(page, "[data-f=empty]", "empty");
      await shot(page, "inbox-empty", dark);
      expect(await serious(page), "empty").toEqual([]);
    });
  });
}

test("inbox read page: the boxes of the Mobile canvas Inbox-Read, 1 px", async ({
  page,
}) => {
  await open(page, "inbox", false);
  await expect(page.locator("[data-f=lbar]")).toBeVisible();
  await page.getByRole("tab", { name: /^Tất cả/ }).click();
  await page.locator("[data-f=items] [data-f=it]").first().click();
  const read = page.getByRole("main", { name: "Chi tiết thông báo" });
  await expect(read).toBeVisible();
  await page.waitForTimeout(400);
  const main = (await read.boundingBox())!;
  const rel = async (selector: string, index = 0) => {
    const b = await box(page, selector, index);
    return { ...b, x: b.x - main.x, y: b.y - main.y };
  };
  // [x, y, width, height] from the artboard's `.nbar` (the top of the page), the nav of 44 px and its buttons.
  near(await rel("[data-f=rbar]"), [0, 0, 390, 44], "nav bar");
  near(await rel("[data-f=back]"), [4, 0, 97.4, 44], "back", [0, 1, 3]);
  near(await rel("[data-f=read] [data-f=ib]", 0), [254, 0, 44, 44], "previous");
  near(await rel("[data-f=read] [data-f=ib]", 1), [298, 0, 44, 44], "next");
  near(await rel("[data-f=read] [data-f=ib]", 2), [342, 0, 44, 44], "more");
  // The event line: a 40 px mark at the 16 px gutter, 16 px under the bar.
  const event = await rel("[data-f=event]");
  near({ ...event, height: 40 }, [16, 60, 358, 40], "event row");
  // The pinned bar: two 52 px buttons side by side (artboard 175 px each, 8 px gap), 8 px under the bar's top.
  const foot = await rel("[data-f=foot]");
  near({ ...foot, y: 0, height: 0 }, [0, 0, 390, 0], "pinned bar width");
  const done = await rel("[data-f=done]");
  const snooze = await rel("[data-f=snooze]");
  near({ ...done, y: done.y - foot.y }, [16, 8, 175, 52], "done button");
  near({ ...snooze, y: snooze.y - foot.y }, [199, 8, 175, 52], "snooze button");
  expect(
    foot.y + foot.height + 0.5,
    "the bar ends at the page's bottom",
  ).toBeGreaterThanOrEqual(main.height);
  // The open row: 56 px, the text at the 16 px gutter.
  const openRow = await rel("[data-f=open]");
  expect.soft(openRow.height, "open row height").toBeGreaterThanOrEqual(55.5);
  expect.soft(openRow.x, "open row is edge to edge").toBeCloseTo(0, 0);
});

test.describe("my work at 390 px", () => {
  for (const dark of [false, true]) {
    test(`row menu is a sheet: Mark done is reachable, and no row repeats "Không có hạn", ${dark ? "dark" : "light"}`, async ({
      page,
    }) => {
      await open(page, "my-work", dark);
      await expect(
        page.locator('[data-f="row"][data-item-id]').first(),
      ).toBeVisible();
      await page.waitForTimeout(400);
      expect(await overflow(page)).toBeLessThanOrEqual(0);
      await shot(page, "my-work-list", dark);

      // The group header says "Không có hạn" once; its rows do not.
      const repeated = await page
        .locator('[data-f="row"] [data-f="cdu"]')
        .filter({ hasText: "Không có hạn" })
        .count();
      expect(repeated, 'rows saying "Không có hạn"').toBe(0);
      // A due word is one line.
      const wrapped = await page.evaluate(() =>
        [...document.querySelectorAll('[data-f="row"] [data-f="cdu"]')]
          .filter((element) => {
            const lines = [...element.childNodes].filter(
              (node) => node.nodeType === 3 && node.textContent?.trim(),
            );
            return (
              lines.length > 0 && element.getBoundingClientRect().width < 40
            );
          })
          .map((element) => element.textContent),
      );
      expect(wrapped).toEqual([]);

      await page.getByRole("button", { name: "Thao tác cho ERP-142" }).click();
      const sheet = page
        .getByRole("dialog", { name: "ERP-142" })
        .or(page.getByRole("dialog").filter({ hasText: "Mở việc" }));
      await expect(sheet).toBeVisible();
      await page.waitForTimeout(400);
      await shot(page, "my-work-menu", dark);
      const markDone = sheet.getByRole("button", { name: "Đánh dấu xong" });
      await expect(markDone).toBeVisible();
      const b = (await markDone.boundingBox())!;
      expect(
        b.y + b.height,
        "Mark done is inside the viewport",
      ).toBeLessThanOrEqual(844);
      expect(b.height).toBeGreaterThanOrEqual(55.5);
      await expect(
        sheet.getByRole("button", { name: "Mở việc" }),
      ).toBeVisible();
      expect(await serious(page), "row menu").toEqual([]);
      await page.keyboard.press("Escape");
      await expect(sheet).toBeHidden();
    });
  }
});
