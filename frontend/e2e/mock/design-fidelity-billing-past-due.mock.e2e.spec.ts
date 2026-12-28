import { expect, test, type Locator, type Page } from "@playwright/test";

/**
 * Design fidelity of the past-due banner at 1440x900, light and dark, every box within 1 px of the `Final-Billing` board,
 * state `qua-han`, rendered with `render.py` at the same viewport. Run with VITE_MOCK_STATE=billing-past-due.
 * The setup header is the frame shared with Members, Teams and Settings, 2.5 px taller than this board draws it, so every y
 * is measured from the top of the content under the header.
 * The page of the real backend draws the same component with its own words and without the bank transfer, which nothing serves.
 */
const BOARD_CONTENT_TOP = 80.6;

const scenario = process.env.VITE_MOCK_STATE ?? "default";
const persona = process.env.VITE_MOCK_PERSONA ?? "owner";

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
      expect
        .soft(
          Math.abs(actual[key] - want),
          `${name} ${key} ${actual[key]} vs ${want}`,
        )
        .toBeLessThanOrEqual(1);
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

/** A computed colour as "r,g,b" painted over the ground it lies on, whatever notation the tokens use. */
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
  await page.goto("/workspaces/mock-workspace-primary/billing");
  await expect(page.locator("[data-f=banner]")).toBeVisible({
    timeout: 20_000,
  });
  await page.waitForTimeout(500);
}

for (const dark of [false, true]) {
  test(`the past-due banner sits where the board draws it (${dark ? "dark" : "light"})`, async ({
    page,
  }) => {
    test.skip(
      scenario !== "billing-past-due" || persona !== "owner",
      "Assertions need the overdue world and the owner persona",
    );
    await open(page, dark);
    const banner = page.locator("[data-f=banner]");
    const lines = banner.getByRole("listitem");
    const paragraphs = banner.locator("p");
    const buttons = banner.getByRole("button");

    await expectBox("banner", banner, {
      x: 496,
      y: 167.2,
      width: 916,
      height: 143.6,
    });
    await expectBox("sign", banner.locator("svg"), {
      x: 513,
      y: 183.2,
      width: 18,
      height: 18,
    });
    await expectBox(
      "title",
      banner.getByText("Hoá đơn HĐ-2026-0131 quá hạn thanh toán"),
      { x: 543, y: 182.2, width: 703, height: 20.3 },
    );
    await expectBox("reason", paragraphs.nth(0), {
      x: 543,
      y: 206.5,
      width: 703,
      height: 19.5,
    });
    await expectBox("lines", banner.getByRole("list"), {
      x: 543,
      y: 232,
      width: 703,
      height: 40.3,
    });
    await expectBox("grace line", lines.nth(0), {
      x: 561,
      y: 232,
      height: 20.1,
    });
    await expectBox("grace lead", lines.nth(0).locator("b"), { width: 95 });
    await expectBox("restricted line", lines.nth(1), {
      x: 561,
      y: 252.2,
      height: 20.1,
    });
    await expectBox("restricted lead", lines.nth(1).locator("b"), {
      width: 209,
    });
    await expectBox("nothing is lost", paragraphs.nth(1), {
      x: 543,
      y: 276.3,
      width: 703,
      height: 19.5,
    });
    await expectBox("nothing is lost, lead", paragraphs.nth(1).locator("b"), {
      width: 271,
    });
    for (const [index, name] of [
      "Thanh toán ngay",
      "Đổi thẻ",
      "Chuyển khoản",
    ].entries()) {
      await expect(buttons.nth(index)).toHaveText(name);
      await expectBox(name, buttons.nth(index), {
        x: 1258,
        y: 182.2 + index * 38,
        width: 137,
        height: 32,
      });
    }

    const title = banner.locator("b").first();
    expect(await style(title, "font-size")).toBe("14px");
    expect(await style(title, "font-weight")).toBe("650");
    expect(await style(lines.nth(0), "font-size")).toBe("13px");
    expect(await style(lines.nth(0).locator("b"), "font-weight")).toBe("700");
    expect(await style(banner, "border-top-left-radius")).toBe("12px");
    expect(await colour(title)).toBe(dark ? "230,233,238" : "22,26,33");
    if (!dark)
      expect(await colour(buttons.nth(0), "background-color")).toBe(
        "22,102,204",
      );
  });
}
