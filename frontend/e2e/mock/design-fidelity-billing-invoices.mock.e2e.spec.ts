import { expect, test, type Locator, type Page } from "@playwright/test";

/**
 * Design fidelity of the invoices page at 1440x900, light and dark, every box within 1 px of the
 * `Final-Billing` board, state `hoa-don`, rendered with `render.py` at the same viewport.
 * Where the page differs on purpose the box is asserted by what the two share:
 *  - the page shows only what the payment provider reports, so the board's payment method ("bằng Visa"), buyer
 *    address, day-by-day formula, VAT percent and "e-invoice sent" row are not drawn: the card is shorter and the
 *    boxes under the first line are asserted by their size and their distance to the box above;
 *  - the board's first row wraps that formula over two lines (69.6 px); the page's has one line of dates, so it is
 *    the board's 56 px one-line row, and the third row, whose text wraps on both, is 72.1 px on both;
 *  - the setup header is the frame shared with Members, Teams and Settings, 2.5 px taller than this board draws it,
 *    so every y is measured from the top of the content under the header;
 *  - the status tag takes the design system's success colours (light text 10,119,54 on 224,247,228; the board draws
 *    31,107,67 on 229,243,234), and in dark the card and the selected row are the tokens' (21,26,33 and 22,35,52; the
 *    board draws 26,32,40 and a translucent blue over it). Every other colour is asserted equal.
 */
const BOARD_CONTENT_TOP = 80.6;

const scenario = process.env.VITE_MOCK_STATE ?? "default";
const persona = process.env.VITE_MOCK_PERSONA ?? "owner";
const INVOICES = "/workspaces/mock-workspace-primary/billing?view=invoices";

test.use({ viewport: { width: 1440, height: 900 } });

interface Box {
  readonly x: number;
  readonly y: number;
  readonly width: number;
  readonly height: number;
}

async function box(locator: Locator): Promise<Box> {
  const found = await locator.first().boundingBox();
  expect(found, "the box is on the page").not.toBeNull();
  return found as Box;
}

async function expectBox(
  name: string,
  locator: Locator,
  expected: Partial<Box>,
) {
  const found = await box(locator);
  const content = await box(locator.page().locator("[data-f=content]"));
  const actual = { ...found, y: found.y - content.y + BOARD_CONTENT_TOP };
  for (const key of ["x", "y", "width", "height"] as const) {
    const want = expected[key];
    if (want !== undefined)
      expect(
        Math.abs(actual[key] - want),
        `${name} ${key} ${actual[key]} vs ${want}`,
      ).toBeLessThanOrEqual(1);
  }
}

const style = (locator: Locator, name: string) =>
  locator
    .first()
    .evaluate(
      (element, property) =>
        getComputedStyle(element).getPropertyValue(property),
      name,
    );

/** A computed colour as "r,g,b", whatever notation the tokens use. */
const colour = (locator: Locator, name = "color") =>
  locator.first().evaluate((element, property) => {
    const canvas = document.createElement("canvas");
    canvas.width = canvas.height = 1;
    const context = canvas.getContext("2d", { willReadFrequently: true })!;
    context.fillStyle = getComputedStyle(element).getPropertyValue(property);
    context.fillRect(0, 0, 1, 1);
    return [...context.getImageData(0, 0, 1, 1).data].slice(0, 3).join(",");
  }, name);

async function open(page: Page, dark: boolean) {
  await page.addInitScript(
    (mode) => {
      try {
        window.localStorage.setItem("notrelix-locale", "vi");
        window.localStorage.setItem("notrelix-theme-mode", mode);
      } catch {
        // Private mode: defaults apply.
      }
    },
    dark ? "dark" : "light",
  );
  await page.goto(INVOICES);
  await expect(
    page.getByRole("heading", { level: 3, name: "HĐ-2026-0112" }),
  ).toBeVisible({ timeout: 20_000 });
  await page.waitForTimeout(500);
}

for (const dark of [false, true]) {
  test(`the invoice list and the open invoice sit where the board draws them (${dark ? "dark" : "light"})`, async ({
    page,
  }) => {
    test.skip(
      scenario !== "default" || persona !== "owner",
      "Assertions need the default world and the owner persona",
    );
    await open(page, dark);
    const main = page.locator("[data-f=billing-invoices]");
    const list = main.locator("[data-f=list]");
    const card = main.locator("[data-f=invd]");
    const rows = list.getByRole("row");

    await expectBox("back link", main.getByRole("link").first(), {
      x: 496,
      y: 102.6,
      height: 18.8,
    });
    await expectBox("title", main.getByRole("heading", { level: 2 }), {
      x: 496,
      y: 137.5,
      height: 26.1,
    });
    await expectBox("lede", main.locator("[data-f=ph] p"), {
      x: 496,
      y: 166.6,
      height: 19.5,
    });
    await expectBox("list", list, { x: 496, y: 202.1, width: 504 });
    await expectBox("list head", rows.nth(0), {
      x: 497,
      y: 203.1,
      width: 502,
      height: 37,
    });
    await expectBox("first row", rows.nth(1), {
      x: 497,
      y: 240.1,
      width: 502,
      height: 56,
    });
    await expectBox("second row", rows.nth(2), { x: 497, height: 56 });
    await expectBox("third row", rows.nth(3), { x: 497, height: 72.1 });
    await expectBox("number", rows.nth(1).getByRole("link"), {
      x: 511,
      width: 96,
      height: 17,
    });
    await expectBox("content cell", rows.nth(1).getByRole("cell").nth(1), {
      x: 673,
      width: 188,
    });
    await expectBox("status tag", rows.nth(1).locator("[data-f=tag]"), {
      x: 873,
      width: 99,
      height: 20,
    });

    await expectBox("card", card, { x: 1020, y: 202.1, width: 392 });
    await expectBox("card title", card.getByRole("heading", { level: 3 }), {
      x: 1037,
      y: 219.1,
      width: 120,
      height: 23.2,
    });
    await expectBox("card tag", card.locator("[data-f=tag]"), {
      x: 1165,
      y: 220.7,
      width: 99,
      height: 20,
    });
    const amounts = card.getByRole("table");
    const lines = amounts.getByRole("row");
    await expectBox("amounts", amounts, { x: 1037, width: 358 });
    await expectBox("first line", lines.nth(0), {
      x: 1038,
      width: 356,
      height: 73.6,
    });
    await expectBox("subtotal", lines.nth(1), { x: 1038, height: 37.8 });
    await expectBox("tax", lines.nth(2), { x: 1038, height: 37.8 });
    await expectBox("total", lines.nth(3), {
      x: 1038,
      width: 356,
      height: 39.3,
    });
    const download = card.getByRole("button", { name: "Tải PDF" });
    await expectBox("download", download, {
      x: 1037,
      width: 100,
      height: 32,
    });
    const note = card.locator("[data-f=info]");
    await expectBox("note", note, { x: 1037, width: 358, height: 59.5 });
    // The card's 12 px rhythm between its blocks.
    const above = await box(download);
    expect(
      Math.abs((await box(note)).y - (above.y + above.height) - 12),
    ).toBeLessThanOrEqual(1);

    expect(await style(card.getByRole("heading"), "font-size")).toBe("16px");
    expect(await style(card.getByRole("heading"), "font-weight")).toBe("650");
    expect(await style(rows.nth(1), "font-size")).toBe("13px");
    expect(await style(lines.nth(3), "font-size")).toBe("14px");
    const [text, meta, ground] = dark
      ? ["230,233,238", "143,153,167", "14,17,22"]
      : ["22,26,33", "95,104,117", "247,248,250"];
    expect(await colour(main.getByRole("heading", { level: 2 }))).toBe(text);
    expect(await colour(main.locator("[data-f=ph] p"))).toBe(meta);
    expect(await colour(rows.nth(0))).toBe(meta);
    expect(await colour(rows.nth(0), "background-color")).toBe(ground);
    expect(await colour(rows.nth(1))).toBe(text);
    expect(await colour(lines.nth(3), "background-color")).toBe(ground);
    expect(await colour(note)).toBe(dark ? "170,179,192" : "79,88,102");
    if (!dark) {
      expect(await colour(rows.nth(1), "background-color")).toBe("231,240,252");
      expect(await colour(card, "background-color")).toBe("255,255,255");
    }
  });
}
