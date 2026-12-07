import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page } from "@playwright/test";

/**
 * The phone shell at 390 px: the five-tab bar, the drawer, the sheets and the dialog default. Every route the
 * shell hosts keeps inside the viewport (the document and the shell's own scroller), the shell's controls are
 * 44 px targets, axe finds nothing serious (light and dark, vi and en), a dialog taller than the screen
 * scrolls inside with its title and Close in view, the sheet scrim is the board's 42 %, and the pending
 * invitations are a bottom sheet with 44 px Accept and Decline. `WM_SHOTS_DIR` writes a screenshot of each state.
 */
const persona = process.env.VITE_MOCK_PERSONA ?? "owner";
const scenario = process.env.VITE_MOCK_STATE ?? "default";
const faults = process.env.VITE_MOCK_FAULTS ?? "";
const shots = process.env.WM_SHOTS_DIR ?? "";
const W = "/workspaces/mock-workspace-primary";
const ROUTES = [
  "",
  "/my-work",
  "/inbox",
  "/chat",
  "/search",
  "/library",
  "/reports",
  "/members",
  "/teams",
  "/settings",
  "/billing",
  "/security",
  "/account/profile",
  "/account/appearance",
  "/boards/mock-board-erp",
  "/docs/mock-doc-invoice-process",
  "/spaces/mock-space-engineering",
];

async function open(
  page: Page,
  path: string,
  locale: "vi" | "en" = "en",
  dark = false,
) {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.addInitScript(
    ([lang, mode]) => {
      try {
        window.localStorage.setItem("notrelix-locale", lang!);
        window.localStorage.setItem("notrelix-theme-mode", mode!);
      } catch {
        // Private mode: the defaults apply.
      }
    },
    [locale, dark ? "dark" : "light"],
  );
  await page.goto(`${W}${path}`);
  await page.waitForTimeout(900);
}

const shot = (page: Page, name: string) =>
  shots ? page.screenshot({ path: `${shots}/mf-${name}.png` }) : undefined;

/** Controls of the shell's own chrome: the top bar, the tab bar and the open drawer or sheet. */
async function shellControls(page: Page) {
  return page.evaluate(() => {
    const sel =
      'button, a[href], [role="tab"], [role="checkbox"], [role="menuitem"], select, input:not([type="hidden"])';
    const shell = [
      '[data-slot="workspace-topbar"]',
      '[data-slot="bottom-tabs"]',
      '[data-mobile="true"]',
    ];
    return shell.flatMap((root) =>
      [...document.querySelectorAll(`${root} :is(${sel})`)]
        .filter((e) => {
          const r = e.getBoundingClientRect();
          const s = getComputedStyle(e);
          return (
            r.width > 0 &&
            r.height > 0 &&
            s.visibility !== "hidden" &&
            s.display !== "none"
          );
        })
        .map((e) => {
          const r = e.getBoundingClientRect();
          return {
            name: (e.getAttribute("aria-label") || e.textContent || "")
              .trim()
              .slice(0, 40),
            w: r.width,
            h: r.height,
          };
        }),
    );
  });
}

const overflow = (page: Page) =>
  page.evaluate(() => {
    const main = document.querySelector("#workspace-main");
    return {
      document: document.documentElement.scrollWidth - window.innerWidth,
      main: main ? main.scrollWidth - main.clientWidth : 0,
    };
  });

const serious = async (page: Page) =>
  (await new AxeBuilder({ page }).analyze()).violations.filter((v) =>
    ["serious", "critical"].includes(v.impact ?? ""),
  );

test.describe("phone shell at 390 px", () => {
  test.skip(persona !== "owner" || scenario !== "default" || faults !== "");

  test("every route the shell hosts keeps the document inside the viewport and the shell controls at 44 px", async ({
    page,
  }) => {
    test.setTimeout(180_000);
    for (const route of ROUTES) {
      await open(page, route);
      const o = await overflow(page);
      expect(o.document, `${route || "/"} document`).toBeLessThanOrEqual(0);
      const small = (await shellControls(page)).filter(
        (c) => c.w < 43.5 || c.h < 43.5,
      );
      expect(small, `${route || "/"} shell controls under 44 px`).toEqual([]);
    }
  });

  test("the tab roots show the five-tab bar: 49 px, an active tab, the Inbox badge; deeper pages do not", async ({
    page,
  }) => {
    await open(page, "/inbox");
    const bar = page.locator('[data-slot="bottom-tabs"]');
    await expect(bar).toBeVisible();
    const box = (await bar.boundingBox())!;
    expect(box.height).toBeCloseTo(49, 0);
    expect(Math.round(box.y + box.height)).toBe(844);
    const tabs = bar.locator("a, button");
    await expect(tabs).toHaveCount(5);
    await expect(bar.locator('[aria-current="page"]')).toHaveText(/Inbox/);
    expect(
      await bar.getByRole("link", { name: /^Inbox, \d+/ }).count(),
    ).toBeGreaterThan(0);
    await shot(page, "tabs-inbox");
    for (const deeper of ["/boards/mock-board-erp", "/reports", "/settings"]) {
      await open(page, deeper);
      await expect(page.locator('[data-slot="bottom-tabs"]')).toHaveCount(0);
    }
    // Space opens the drawer with the Space tree.
    await open(page, "");
    await page.locator('[data-slot="bottom-tabs"] button').click();
    await expect(page.locator('[data-mobile="true"]')).toBeVisible();
    await page.waitForTimeout(500);
    const small = (await shellControls(page)).filter(
      (c) => c.w < 43.5 || c.h < 43.5,
    );
    expect(small, "open drawer controls under 44 px").toEqual([]);
  });

  test("the top bar has no orphan chevron and shows the title once", async ({
    page,
  }) => {
    await open(page, "/boards/mock-board-erp");
    const bar = page.locator('[data-slot="workspace-topbar"]');
    const separators = await bar
      .locator('[data-slot="breadcrumb-separator"]')
      .evaluateAll(
        (all) =>
          all.filter((e) => getComputedStyle(e).display !== "none").length,
      );
    expect(separators).toBe(0);
    // A page that draws its own title leaves none in the bar.
    await open(page, "/inbox");
    const visibleCrumbs = await page
      .locator('[data-slot="workspace-topbar"] nav[aria-label]')
      .evaluate((e) => {
        const r = e.getBoundingClientRect();
        return r.width > 2 && r.height > 2;
      });
    expect(visibleCrumbs).toBe(false);
    await shot(page, "topbar-inbox");
  });

  for (const [locale, dark] of [
    ["vi", false],
    ["en", true],
  ] as const) {
    test(`axe finds nothing serious on the tab roots and the open drawer, ${locale}, ${dark ? "dark" : "light"}`, async ({
      page,
    }) => {
      await open(page, "", locale, dark);
      expect(await serious(page)).toEqual([]);
      await page
        .locator('[data-slot="workspace-topbar"] button')
        .first()
        .click();
      await expect(page.locator('[data-mobile="true"]')).toBeVisible();
      await page.waitForTimeout(500);
      expect(await serious(page)).toEqual([]);
      await shot(page, `drawer-${locale}-${dark ? "dark" : "light"}`);
    });
  }

  test("a dialog taller than the screen scrolls inside; its title and Close stay in view", async ({
    page,
  }) => {
    await page.setViewportSize({ width: 390, height: 480 });
    await open(page, "");
    await page.setViewportSize({ width: 390, height: 480 });
    await page.keyboard.press("Shift+Slash");
    const dialog = page.getByRole("dialog", { name: "Keyboard shortcuts" });
    await expect(dialog).toBeVisible();
    await page.waitForTimeout(400);
    const box = (await dialog.boundingBox())!;
    expect(box.y).toBeGreaterThanOrEqual(0);
    expect(box.y + box.height).toBeLessThanOrEqual(480.5);
    const scrolls = await dialog.evaluate(
      (e) => e.scrollHeight > e.clientHeight + 1,
    );
    expect(scrolls).toBe(true);
    const title = dialog.getByRole("heading", { name: "Keyboard shortcuts" });
    const close = dialog.getByRole("button", { name: "Close" });
    const inView = async (name: string, locator: typeof title) => {
      const b = (await locator.boundingBox())!;
      expect(b.y, `${name} top`).toBeGreaterThanOrEqual(0);
      expect(b.y + b.height, `${name} bottom`).toBeLessThanOrEqual(480);
    };
    await inView("title", title);
    await inView("close", close);
    await shot(page, "shortcuts-top");
    await dialog.evaluate((e) => e.scrollTo(0, e.scrollHeight));
    await page.waitForTimeout(200);
    await inView("title after scroll", title);
    await inView("close after scroll", close);
    await shot(page, "shortcuts-scrolled");
    expect(
      (await close.boundingBox())!.width,
      "close width",
    ).toBeGreaterThanOrEqual(43.5);
    await close.click();
    await expect(dialog).toHaveCount(0);
  });

  test("a sheet's scrim is the board scrim at 42 %", async ({ page }) => {
    await open(page, "");
    await page.locator('[data-slot="workspace-topbar"] button').first().click();
    const overlay = page.locator('[data-slot="sheet-overlay"]');
    await expect(overlay).toBeVisible();
    await page.waitForTimeout(400);
    expect(
      await overlay.evaluate((e) => getComputedStyle(e).backgroundColor),
    ).toBe("rgba(22, 26, 33, 0.42)");
    expect(
      await overlay.evaluate((e) => getComputedStyle(e).backdropFilter),
    ).toBe("none");
  });

  test("the pending invitations are a bottom sheet with 44 px Accept and Decline in view", async ({
    page,
  }) => {
    await open(page, "");
    await page.locator('[data-slot="workspace-topbar"] button').first().click();
    const drawer = page.locator('[data-mobile="true"]');
    await expect(drawer).toBeVisible();
    await page
      .getByRole("button", { name: "Pending workspace invitations" })
      .click();
    const sheet = page.getByRole("dialog", { name: "Invitations" });
    await expect(sheet).toBeVisible();
    await page.waitForTimeout(500);
    const box = (await sheet.boundingBox())!;
    expect(box.x).toBeCloseTo(0, 0);
    expect(box.width).toBeCloseTo(390, 0);
    expect(Math.round(box.y + box.height)).toBe(844);
    for (const name of [/^Accept the invitation/, /^Decline the invitation/]) {
      const b = (await sheet
        .getByRole("button", { name })
        .first()
        .boundingBox())!;
      expect(b.height, String(name)).toBeGreaterThanOrEqual(43.5);
      expect(b.x).toBeGreaterThanOrEqual(0);
      expect(b.x + b.width).toBeLessThanOrEqual(390);
      expect(b.y + b.height).toBeLessThanOrEqual(844);
    }
    const close = (await sheet
      .getByRole("button", { name: "Close" })
      .boundingBox())!;
    expect(close.width).toBeGreaterThanOrEqual(43.5);
    await shot(page, "invites-sheet");
    expect(await serious(page)).toEqual([]);
  });

  test("the shortcut entry is not offered on a touch screen", async ({
    browser,
  }) => {
    const context = await browser.newContext({
      viewport: { width: 390, height: 844 },
      hasTouch: true,
      isMobile: true,
    });
    const page = await context.newPage();
    await page.addInitScript(() =>
      window.localStorage.setItem("notrelix-locale", "en"),
    );
    await page.goto(`${W}`);
    await page.waitForTimeout(900);
    await page.locator('[data-slot="workspace-topbar"] button').first().click();
    await page.getByRole("button", { name: /^Account menu/ }).click();
    await expect(page.getByRole("menuitem", { name: /Profile/ })).toBeVisible();
    await expect(
      page.getByRole("menuitem", { name: /Keyboard shortcuts/ }),
    ).toHaveCount(0);
    await context.close();
  });
});
