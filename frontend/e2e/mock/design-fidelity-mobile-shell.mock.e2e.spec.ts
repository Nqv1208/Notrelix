import { pathToFileURL } from "node:url";
import { expect, test, type Page } from "@playwright/test";

/**
 * The phone shell against the owner Mobile canvas boards (copied into `docs/design/mockups/2026-10/src/`, README
 * "Mobile canvas boards"): `Mobile-Home` (the five-tab bar), `Mobile-Home-WS-Drawer` (the navigation drawer),
 * `Mobile-Shortcuts-Sheet`, `Mobile-Home-Invitations-Sheet` and `Mobile-Home-Invitations-Empty`. The boards open as
 * static files and their boxes are read live, so no number is copied here. The boards draw the iPhone's 54 px top
 * and 34 px bottom insets; the app takes them from `--safe-top` and `--safe-bottom`, set to the same here.
 * Every box is within 1 px, except where noted:
 * - the tab is a 44 px target on a 42 px drawn tab: it is compared by its centre and width, and its icon and
 *   badge by their own boxes;
 * - the drawer starts with the workspaces (the board adds an "all workspaces" entry above them): the marks are
 *   compared by size, x and pitch;
 * - a sheet is as tall as its content in the app and has a fixed top in a board: its boxes are compared from
 *   its own top edge. Text widths are not compared (the board loads a web font the runner may lack).
 */
const BOARDS = "../docs/design/mockups/2026-10/src";
const W = "/workspaces/mock-workspace-primary";
const persona = process.env.VITE_MOCK_PERSONA ?? "owner";
const scenario = process.env.VITE_MOCK_STATE ?? "default";

type Box = readonly [number, number, number, number];
const boxOf = (e: Element): Box => {
  const r = e.getBoundingClientRect();
  return [r.x, r.y, r.width, r.height];
};

async function board(page: Page, file: string) {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto(
    pathToFileURL(`${process.cwd()}/${BOARDS}/Mobile-${file}.dc.html`).href,
    { waitUntil: "domcontentloaded" },
  );
  await page.waitForTimeout(400);
}

async function app(page: Page, path = "") {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.addInitScript(() => {
    try {
      window.localStorage.setItem("notrelix-locale", "vi");
    } catch {
      // Private mode: the defaults apply.
    }
  });
  await page.goto(`${W}${path}`);
  await page.waitForTimeout(900);
  await page.evaluate(() => {
    document.documentElement.style.setProperty("--safe-top", "54px");
    document.documentElement.style.setProperty("--safe-bottom", "34px");
  });
  await page.waitForTimeout(150);
}

const near = (actual: Box, expected: Box, what: string, within = 1) =>
  actual.forEach((v, i) =>
    expect(
      Math.abs(v - expected[i]!),
      `${what} [${["x", "y", "w", "h"][i]}] ${v} vs ${expected[i]}`,
    ).toBeLessThanOrEqual(within),
  );

/** A box relative to the top-left corner of `origin`. */
const rel = (box: Box, origin: Box): Box => [
  box[0] - origin[0],
  box[1] - origin[1],
  box[2],
  box[3],
];

test.describe("the phone shell equals the Mobile canvas boards", () => {
  test.skip(persona !== "owner" || scenario !== "default");

  test("the five-tab bar is the Home board's tab bar", async ({ page }) => {
    await board(page, "Home");
    const expected = await page.evaluate(() => {
      const box = (e: Element) => {
        const r = e.getBoundingClientRect();
        return [r.x, r.y, r.width, r.height];
      };
      const bar = document.querySelector(".tabbar")!;
      return {
        bar: box(bar),
        tabs: [...bar.querySelectorAll(".tab")].map(box),
        icons: [...bar.querySelectorAll(".tab > svg")].map(box),
        badges: [...bar.querySelectorAll(".bdg")].map(box),
        tabsWithBadge: [...bar.querySelectorAll(".tab")].map(
          (t) => !!t.querySelector(".bdg"),
        ),
      };
    });
    await app(page, "/inbox");
    const got = await page.evaluate(() => {
      const box = (e: Element) => {
        const r = e.getBoundingClientRect();
        return [r.x, r.y, r.width, r.height];
      };
      const bar = document.querySelector('[data-slot="bottom-tabs"]')!;
      const tabs = [...bar.children].filter((c) => c.tagName !== "I");
      return {
        bar: box(bar),
        tabs: tabs.map(box),
        icons: tabs.map((t) => box(t.querySelector("svg")!)),
        badges: [...bar.querySelectorAll('[data-slot="bottom-tab-badge"]')].map(
          box,
        ),
        tabsWithBadge: tabs.map(
          (t) => !!t.querySelector('[data-slot="bottom-tab-badge"]'),
        ),
        topBorder: getComputedStyle(bar).borderTopWidth,
      };
    });
    near(got.bar as Box, expected.bar as Box, "tab bar");
    expect(got.tabs).toHaveLength(5);
    expected.tabs.forEach((t, i) => {
      const g = got.tabs[i] as Box;
      const e = t as Box;
      expect(Math.abs(g[0] - e[0]), `tab ${i} x`).toBeLessThanOrEqual(1);
      expect(Math.abs(g[2] - e[2]), `tab ${i} w`).toBeLessThanOrEqual(1);
      expect(
        Math.abs(g[1] + g[3] / 2 - (e[1] + e[3] / 2)),
        `tab ${i} centre`,
      ).toBeLessThanOrEqual(1);
      near(got.icons[i] as Box, expected.icons[i] as Box, `icon ${i}`);
    });
    // The mock world has badges on the Inbox and Chat tabs (the board's: My work, Chat, Inbox): each drawn
    // badge sits where the board puts it.
    got.badges.forEach((b) => {
      const tabIndex = got.tabs.findIndex(
        (t) =>
          (b as Box)[0] >= (t as Box)[0] &&
          (b as Box)[0] < (t as Box)[0] + (t as Box)[2],
      );
      const e = expected.badges[
        expected.tabsWithBadge
          .map((has, i) => (has ? i : -1))
          .filter((i) => i >= 0)
          .indexOf(tabIndex)
      ] as Box | undefined;
      // The width follows the count ("23" is wider than the board's "2"): x, y and height are compared.
      if (e)
        near(
          [(b as Box)[0], (b as Box)[1], 0, (b as Box)[3]],
          [e[0], e[1], 0, e[3]],
          `badge on tab ${tabIndex}`,
        );
    });
  });

  test("the drawer is the Home-WS-Drawer board: 332 px, a 76 px rail and the panel", async ({
    page,
  }) => {
    await board(page, "Home-WS-Drawer");
    const expected = await page.evaluate(() => {
      const box = (e: Element) => {
        const r = e.getBoundingClientRect();
        return [r.x, r.y, r.width, r.height];
      };
      const drawer = document.querySelector(".drw")!;
      const marks = [...drawer.querySelectorAll(".rail .ri .tile")];
      return {
        drawer: box(drawer),
        radius: getComputedStyle(drawer).borderTopRightRadius,
        rail: box(drawer.querySelector(".rail")!),
        panel: box(drawer.querySelector(".dp")!),
        marks: marks.map(box),
        items: [...drawer.querySelectorAll(".rail .ri")].map(box),
      };
    });
    await app(page);
    await page.locator('[data-slot="workspace-topbar"] button').first().click();
    const drawer = page.locator('[data-mobile="true"]');
    await expect(drawer).toBeVisible();
    await page.waitForTimeout(600);
    const got = await page.evaluate(() => {
      const box = (e: Element) => {
        const r = e.getBoundingClientRect();
        return [r.x, r.y, r.width, r.height];
      };
      const drawer = document.querySelector('[data-mobile="true"]')!;
      const rail = drawer.querySelector('nav[data-presentation="drawer"]')!;
      const buttons = [...rail.querySelectorAll(":scope > button")];
      return {
        drawer: box(drawer),
        radius: getComputedStyle(drawer).borderTopRightRadius,
        rail: box(rail),
        panelX: (rail.nextElementSibling as Element).getBoundingClientRect().x,
        panelW: (rail.nextElementSibling as Element).getBoundingClientRect()
          .width,
        items: buttons.map(box),
        marks: buttons.map((b) => box(b.querySelector("span")!)),
      };
    });
    near(got.drawer as Box, expected.drawer as Box, "drawer");
    expect(got.radius).toBe(expected.radius);
    near(
      [
        (got.rail as Box)[0],
        (got.rail as Box)[1],
        (got.rail as Box)[2],
        (got.rail as Box)[3],
      ],
      expected.rail as Box,
      "rail",
    );
    expect(
      Math.abs(got.panelX - (expected.panel as Box)[0]),
    ).toBeLessThanOrEqual(1);
    expect(
      Math.abs(got.panelW - (expected.panel as Box)[2]),
    ).toBeLessThanOrEqual(1);
    // The marks: the board's first workspace mark is its 2nd entry (after "all workspaces", index 1).
    const board0 = expected.marks[0] as Box;
    const app0 = got.marks[0] as Box;
    expect(Math.abs(app0[0] - board0[0]), "mark x").toBeLessThanOrEqual(1);
    expect(Math.abs(app0[2] - board0[2]), "mark w").toBeLessThanOrEqual(1);
    expect(Math.abs(app0[3] - board0[3]), "mark h").toBeLessThanOrEqual(1);
    const boardPitch =
      (expected.marks[1] as Box)[1] - (expected.marks[0] as Box)[1];
    const appPitch = (got.marks[1] as Box)[1] - (got.marks[0] as Box)[1];
    expect(Math.abs(appPitch - boardPitch), "mark pitch").toBeLessThanOrEqual(
      1,
    );
    // The rail starts 67 px down (54 inset + 13) like the board's first entry.
    expect(
      Math.abs((got.items[0] as Box)[1] - (expected.items[0] as Box)[1]),
      "first entry y",
    ).toBeLessThanOrEqual(1);
    expect((got.items[0] as Box)[3]).toBeCloseTo(
      (expected.items[0] as Box)[3],
      0,
    );
  });

  test("the shortcuts are the Shortcuts-Sheet board", async ({ page }) => {
    await board(page, "Shortcuts-Sheet");
    const expected = await page.evaluate(() => {
      const box = (e: Element) => {
        const r = e.getBoundingClientRect();
        return [r.x, r.y, r.width, r.height];
      };
      const sheet = document.querySelector(".sheet")!;
      return {
        sheet: box(sheet),
        radius: getComputedStyle(sheet).borderTopLeftRadius,
        grab: box(sheet.querySelector(".grab")!),
        close: box(sheet.querySelector(".shh .ib")!),
        head: box(sheet.querySelector(".shh")!),
        rows: [...sheet.querySelectorAll(".row")].slice(0, 3).map(box),
      };
    });
    await app(page);
    await page.keyboard.press("Shift+Slash");
    const dialog = page.getByRole("dialog", { name: "Phím tắt" });
    await expect(dialog).toBeVisible();
    await page.waitForTimeout(500);
    const got = await dialog.evaluate((el) => {
      const box = (e: Element) => {
        const r = e.getBoundingClientRect();
        return [r.x, r.y, r.width, r.height];
      };
      return {
        sheet: box(el),
        radius: getComputedStyle(el).borderTopLeftRadius,
        grab: box(el.querySelector(":scope > span[aria-hidden]")!),
        close: box(el.querySelector("button")!),
        rows: [...el.querySelectorAll("dl > div")].slice(0, 3).map(box),
      };
    });
    near(got.sheet as Box, expected.sheet as Box, "sheet");
    expect(got.radius).toBe(expected.radius);
    const o = got.sheet as Box;
    const eo = expected.sheet as Box;
    near(rel(got.grab as Box, o), rel(expected.grab as Box, eo), "grab");
    near(rel(got.close as Box, o), rel(expected.close as Box, eo), "close");
    got.rows.forEach((row, i) =>
      near(rel(row as Box, o), rel(expected.rows[i] as Box, eo), `row ${i}`),
    );
  });

  test("the pending invitations are the Home-Invitations-Sheet board", async ({
    page,
  }) => {
    await board(page, "Home-Invitations-Sheet");
    const expected = await page.evaluate(() => {
      const box = (e: Element) => {
        const r = e.getBoundingClientRect();
        return [r.x, r.y, r.width, r.height];
      };
      const sheet = document.querySelector(".sheet")!;
      const row = sheet.querySelector(".row")!;
      return {
        sheet: box(sheet),
        radius: getComputedStyle(sheet).borderTopLeftRadius,
        grab: box(sheet.querySelector(".grab")!),
        close: box(sheet.querySelector(".shh .ib")!),
        tile: box(row.querySelector(".tile")!),
        buttons: [...row.querySelectorAll(".btn")].map(box),
      };
    });
    await app(page);
    await page.locator('[data-slot="workspace-topbar"] button').first().click();
    await page
      .getByRole("button", { name: "Lời mời vào workspace đang chờ" })
      .click();
    const dialog = page.getByRole("dialog", { name: "Lời mời" });
    await expect(dialog).toBeVisible();
    await page.waitForTimeout(600);
    const got = await dialog.evaluate((el) => {
      const box = (e: Element) => {
        const r = e.getBoundingClientRect();
        return [r.x, r.y, r.width, r.height];
      };
      const row = el.querySelector("li")!;
      return {
        sheet: box(el),
        radius: getComputedStyle(el).borderTopLeftRadius,
        grab: box(el.querySelector(":scope > span[aria-hidden]")!),
        close: box(el.querySelector("button")!),
        tile: box(row.querySelector("span[aria-hidden]")!),
        buttons: [...row.querySelectorAll("button")].map(box),
        bottom: el.getBoundingClientRect().bottom,
      };
    });
    expect(Math.abs(got.bottom - 844)).toBeLessThanOrEqual(1);
    expect(got.radius).toBe(expected.radius);
    expect(
      Math.abs((got.sheet as Box)[2] - (expected.sheet as Box)[2]),
    ).toBeLessThanOrEqual(1);
    const o = got.sheet as Box;
    const eo = expected.sheet as Box;
    near(rel(got.grab as Box, o), rel(expected.grab as Box, eo), "grab");
    near(rel(got.close as Box, o), rel(expected.close as Box, eo), "close");
    near(rel(got.tile as Box, o), rel(expected.tile as Box, eo), "tile");
    got.buttons.forEach((b, i) =>
      near(
        rel(b as Box, o),
        rel(expected.buttons[i] as Box, eo),
        `button ${i}`,
      ),
    );
  });

  test("with nothing waiting the sheet is the Home-Invitations-Empty board", async ({
    page,
  }) => {
    await board(page, "Home-Invitations-Empty");
    const expected = await page.evaluate(() => {
      const box = (e: Element) => {
        const r = e.getBoundingClientRect();
        return [r.x, r.y, r.width, r.height];
      };
      const sheet = document.querySelector(".sheet")!;
      const title = [...sheet.querySelectorAll("div")].find(
        (d) =>
          d.getBoundingClientRect().height > 0 &&
          d.children.length === 0 &&
          d.textContent!.startsWith("Chưa có"),
      )!;
      return {
        sheet: box(sheet),
        grab: box(sheet.querySelector(".grab")!),
        close: box(sheet.querySelector(".shh .ib")!),
        title: box(title),
      };
    });
    await app(page);
    await page.locator('[data-slot="workspace-topbar"] button').first().click();
    await page
      .getByRole("button", { name: "Lời mời vào workspace đang chờ" })
      .click();
    const dialog = page.getByRole("dialog", { name: "Lời mời" });
    await expect(dialog).toBeVisible();
    // Answer every invitation: the list empties.
    for (let n = 0; n < 6; n++) {
      const decline = dialog
        .getByRole("button", { name: /^Từ chối lời mời/ })
        .first();
      if (!(await decline.count())) break;
      await decline.click();
      await page.waitForTimeout(500);
    }
    await expect(dialog.getByText("Chưa có lời mời nào").first()).toBeVisible();
    await page.waitForTimeout(400);
    const got = await dialog.evaluate((el) => {
      const box = (e: Element) => {
        const r = e.getBoundingClientRect();
        return [r.x, r.y, r.width, r.height];
      };
      const title = el.querySelector("p.font-semibold")!;
      return {
        sheet: box(el),
        grab: box(el.querySelector(":scope > span[aria-hidden]")!),
        close: box(el.querySelector("button")!),
        title: box(title),
      };
    });
    const o = got.sheet as Box;
    const eo = expected.sheet as Box;
    expect(Math.abs(o[2] - eo[2])).toBeLessThanOrEqual(1);
    near(rel(got.grab as Box, o), rel(expected.grab as Box, eo), "grab");
    near(rel(got.close as Box, o), rel(expected.close as Box, eo), "close");
    const t = rel(got.title as Box, o);
    const et = rel(expected.title as Box, eo);
    expect(Math.abs(t[0] - et[0]), "title x").toBeLessThanOrEqual(1);
    expect(Math.abs(t[1] - et[1]), "title y").toBeLessThanOrEqual(1);
    expect(Math.abs(t[3] - et[3]), "title h").toBeLessThanOrEqual(1);
  });
});
