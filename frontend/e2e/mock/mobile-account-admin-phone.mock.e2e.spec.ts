import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page } from "@playwright/test";

/**
 * Account and workspace admin pages at 390 px (Mobile canvas: Account, Appearance, Notifications-Settings,
 * Integrations, Account-Workspaces, Space tabs), light and dark, in Vietnamese. Every page keeps inside the
 * viewport, its controls are 44 px targets, axe finds nothing serious, and the boxes of the Account list and the
 * Integrations card match the boards within 1 px. `WM_SHOTS_DIR` writes a screenshot of each page.
 */
const persona = process.env.VITE_MOCK_PERSONA ?? "owner";
const scenario = process.env.VITE_MOCK_STATE ?? "default";
const faults = process.env.VITE_MOCK_FAULTS ?? "";
const shots = process.env.WM_SHOTS_DIR ?? "";
const W = "/workspaces/mock-workspace-primary";

const PAGES = [
  { name: "account", url: `${W}/account`, ready: /Giao diện/ },
  { name: "appearance", url: `${W}/account/appearance`, ready: /Giao diện/ },
  {
    name: "notifications",
    url: `${W}/account/notifications`,
    ready: /Thông báo/,
  },
  { name: "security", url: `${W}/account/security`, ready: /Bảo mật/ },
  {
    name: "workspaces",
    url: `${W}/account/workspaces`,
    ready: /Workspace của bạn/,
  },
  { name: "integrations", url: `${W}/integrations`, ready: /Tích hợp/ },
  { name: "settings", url: `${W}/settings`, ready: /Cài đặt/ },
  { name: "reports-work", url: `${W}/reports?view=work`, ready: /Báo cáo/ },
  {
    name: "space",
    url: `${W}/spaces/mock-space-engineering`,
    ready: /Tổng quan|Overview/,
  },
] as const;

const TARGETS =
  "main a[href], main button, main [role=button], main [role=radio], main [role=switch], main [role=combobox], main input:not([type=hidden]), main select";

/**
 * Controls whose box is under 44 px, unless a 44 x 44 square around them is theirs to press: the corners of the
 * square land on the control, on something inside it, on its label, or on the label or row that wraps it (a
 * pseudo-element hit area counts, `elementFromPoint` reads it).
 */
async function undersized(page: Page) {
  return page.evaluate((selector) => {
    const found: string[] = [];
    for (const el of document.querySelectorAll<HTMLElement>(selector)) {
      const box = el.getBoundingClientRect();
      if (el.closest("[hidden], .sr-only") || box.width < 3) continue;
      if (box.height >= 43.5 && box.width >= 43.5) continue;
      if (
        el.tagName === "A" &&
        getComputedStyle(el).display === "inline" &&
        el.closest("p, span, small, li > div")
      )
        continue;
      el.scrollIntoView({ block: "center", inline: "center" });
      const r = el.getBoundingClientRect();
      const label = el.id
        ? document.querySelector(`label[for="${el.id}"]`)
        : null;
      const wrapper = el.closest("label");
      const mine = (hit: Element | null) =>
        hit !== null &&
        (el.contains(hit) ||
          hit.contains(el) ||
          label?.contains(hit) ||
          wrapper?.contains(hit));
      const ok = [-21, 21].every((dx) =>
        [-21, 21].every((dy) =>
          mine(
            document.elementFromPoint(
              Math.min(389, Math.max(0, r.x + r.width / 2 + dx)),
              Math.min(843, Math.max(0, r.y + r.height / 2 + dy)),
            ),
          ),
        ),
      );
      if (!ok)
        found.push(
          `${(el.getAttribute("aria-label") ?? el.textContent ?? el.tagName).trim().slice(0, 40)} ${Math.round(r.width)}x${Math.round(r.height)}`,
        );
    }
    return found;
  }, TARGETS);
}

for (const dark of [false, true]) {
  for (const entry of PAGES) {
    test(`${entry.name} at 390 px: inside the page, 44 px targets, no serious axe violation, ${dark ? "dark" : "light"}`, async ({
      page,
    }) => {
      test.skip(persona !== "owner" || scenario !== "default" || faults !== "");
      await page.setViewportSize({ width: 390, height: 844 });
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
      await page.goto(entry.url);
      await expect(
        page
          .locator("main")
          .getByText(entry.ready)
          .locator("visible=true")
          .first(),
      ).toBeVisible();
      await page.waitForTimeout(600);
      expect(
        await page.evaluate(
          () => document.documentElement.scrollWidth - window.innerWidth,
        ),
      ).toBeLessThanOrEqual(0);
      if (shots)
        await page.screenshot({
          path: `${shots}/${entry.name}-${dark ? "dark" : "light"}.png`,
        });
      expect(await undersized(page)).toEqual([]);
      const serious = (
        await new AxeBuilder({ page }).analyze()
      ).violations.filter((v) =>
        ["serious", "critical"].includes(v.impact ?? ""),
      );
      expect(serious.map((v) => v.id)).toEqual([]);
    });
  }
}

test("account at 390 px is a list of pages with a profile row, no wrapped tab block, and a pushed page has a back bar", async ({
  page,
}) => {
  test.skip(persona !== "owner" || scenario !== "default" || faults !== "");
  await page.setViewportSize({ width: 390, height: 844 });
  await page.addInitScript(() =>
    window.localStorage.setItem("notrelix-locale", "vi"),
  );
  await page.goto(`${W}/account`);
  const list = page.locator('[data-f="phone-list"]');
  await expect(list).toBeVisible();
  // Account board: groups are 16 px in from each side, 14 px radius; rows 52 px; the profile row 92 px.
  const box = async (selector: string, index = 0) =>
    (await page.locator(selector).nth(index).boundingBox())!;
  const profile = await box('[data-f="phone-profile"]');
  expect(Math.abs(profile.height - 92)).toBeLessThanOrEqual(1);
  expect(Math.abs(profile.x - 16)).toBeLessThanOrEqual(1);
  expect(Math.abs(profile.width - 358)).toBeLessThanOrEqual(1);
  const row = await box('[data-f="phone-row"]');
  expect(Math.abs(row.height - 52)).toBeLessThanOrEqual(1);
  expect(
    await list
      .locator("div.overflow-hidden")
      .first()
      .evaluate((el) => getComputedStyle(el).borderTopLeftRadius),
  ).toBe("14px");
  // The chrome above the list is at most 88 px and the list gets at least 70 % of the viewport.
  const content = await page.locator("main").boundingBox();
  expect(profile.y - content!.y).toBeLessThanOrEqual(88);
  expect(await page.locator('[data-f="snav"]').isVisible()).toBe(false);
  expect(await page.locator('[data-f="sn"] svg:visible').count()).toBe(0);

  await page.getByRole("link", { name: "Giao diện" }).first().click();
  const back = page.locator('[data-f="phone-back"]');
  await expect(back).toBeVisible();
  expect((await back.boundingBox())!.height).toBeGreaterThanOrEqual(43.5);
  await back.click();
  await expect(page.locator('[data-f="phone-list"]')).toBeVisible();
});

test("integrations at 390 px keep to the 16 px gutters, with the empty line and the catalog as cards", async ({
  page,
}) => {
  test.skip(persona !== "owner" || scenario !== "default" || faults !== "");
  await page.setViewportSize({ width: 390, height: 844 });
  await page.addInitScript(() =>
    window.localStorage.setItem("notrelix-locale", "vi"),
  );
  await page.goto(`${W}/integrations`);
  const phone = page.locator('[data-f="integrations-phone"]');
  await expect(phone).toBeVisible();
  await expect(phone.locator('[data-f="list-empty"]')).toBeVisible();
  // Integrations board: the cards keep inside the 16 px gutters.
  for (const box of await phone.locator("ul").all()) {
    const b = (await box.boundingBox())!;
    expect(b.x).toBeGreaterThanOrEqual(15);
    expect(b.x + b.width).toBeLessThanOrEqual(375);
  }
});
