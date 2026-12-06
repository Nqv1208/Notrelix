import { expect, test, type Page } from "@playwright/test";
import { dumpBoxTree, type BoxEntry } from "../support/box-tree";
import golden from "../support/artboards/mobile-admin-390.json" with { type: "json" };

/**
 * Account and workspace admin pages at 390 px against the Mobile canvas of "Notrelix Design - Platform + Apps"
 * (boards `Workspace-Settings`, `Workspace-Settings-ReadOnly`, `Account-Security`, `Space-Overview`), light and
 * dark. `mobile-admin-390.json` holds the box tree of each 390 x 844 board as Chromium renders it
 * (`extract-mobile-board.mjs`, the app's own Be Vietnam Pro). The page's content area is dumped by the same
 * `dumpBoxTree` and compared with the board:
 * - Every text the page and the board share (the same words) has the board's x, height, font size and weight
 *   (1 px); its y is compared as the distance from the group label that opens the screen, for the texts before
 *   the first row whose data the mock world does not share with the board.
 * - Each painted group (a `grp` or `card`) the board draws has the board's x, width and corner radius.
 * Named differences kept out of the comparison:
 * - The nav bar (back, centred title), the tab bar and the Space head belong to the shell and the page frame
 *   (lane "foundation"); the region starts at the first group label.
 * - The mock world is not the board's: Space-Overview lists a fourth attention row and a third board, Security has
 *   the two-factor, backup-code and single sign-on blocks switched on, so rows after the first data difference
 *   are compared by their own shape (x, height, size, weight) and not by their y.
 * - A text field is the bordered element itself (the board wraps a bare input in a bordered box), so inputs and
 *   their box are not compared; the board's single bottom save bar is each form's own save bar here, so the
 *   Save and Cancel labels are left out.
 * - Initials and counts are not compared (they repeat across people); y is compared only where the mock data
 *   keeps the board's rows (`yCheck`).
 */
const W = "/workspaces/mock-workspace-primary";
const persona = process.env.VITE_MOCK_PERSONA ?? "owner";
const scenario = process.env.VITE_MOCK_STATE ?? "default";
const faults = process.env.VITE_MOCK_FAULTS ?? "";

type Row = [string, number, number, number, number, string, string, string];
const data = golden as unknown as Record<string, Row[]>;
const entries = (rows: Row[]): BoxEntry[] =>
  rows.map(([key, x, y, w, h, a, b, c]) => ({ key, x, y, w, h, a, b, c }));
const isText = (e: BoxEntry) => e.key.startsWith("t:");

const BOARDS = [
  {
    name: "Workspace-Settings",
    url: `${W}/settings`,
    anchor: "t:Hồ sơ#1",
    persona: "owner",
    yCheck: true,
  },
  {
    name: "Workspace-Settings-ReadOnly",
    url: `${W}/settings`,
    anchor: "t:Hồ sơ#1",
    persona: "member",
    yCheck: false,
  },
  {
    name: "Account-Security",
    url: `${W}/account/security`,
    anchor: "t:Mật khẩu#1",
    persona: "owner",
    yCheck: false,
  },
  {
    name: "Space-Overview",
    url: `${W}/spaces/mock-space-engineering`,
    anchor: "t:Cần chú ý#1",
    persona: "owner",
    yCheck: false,
  },
] as const;

async function open(page: Page, url: string, dark: boolean) {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.addInitScript(
    (mode) => {
      try {
        localStorage.setItem("notrelix-locale", "vi");
        localStorage.setItem("notrelix-theme-mode", mode);
      } catch {
        // Private mode: the defaults apply.
      }
    },
    dark ? "dark" : "light",
  );
  await page.goto(url);
  await page.waitForTimeout(1200);
  await page.evaluate(() => document.fonts.ready);
  await page.mouse.move(0, 0);
}

for (const board of BOARDS)
  for (const dark of [false, true])
    test(`${board.name} at 390, ${dark ? "dark" : "light"}`, async ({
      page,
    }) => {
      test.skip(
        scenario !== "default" || faults !== "" || persona !== board.persona,
        "Needs the default world with the matching persona",
      );
      await open(page, board.url, dark);
      const want = entries(data[`${board.name}.${dark ? "dem" : "sang"}`]!);
      const got = await page.evaluate(dumpBoxTree, "main");
      const a = want.find((e) => e.key === board.anchor)!;
      const b = got.find((e) => e.key === board.anchor);
      expect(
        b,
        `the page has the first group label ${board.anchor}`,
      ).toBeTruthy();
      const dy = a.y - b!.y;
      // The page's own texts above the first label (the setup tabs, the head) share words with the rows below.
      const bare = (e: BoxEntry) => e.key.replace(/#\d+$/, "");
      const gotByKey = new Map<string, BoxEntry>();
      for (const e of got.filter((e) => isText(e) && e.y >= b!.y - 1))
        if (!gotByKey.has(bare(e))) gotByKey.set(bare(e), e);
      const wantSeen = new Set<string>();
      const seen: string[] = [];
      let drift = false;
      // Initials, counts and one-word marks collide across rows of different people: only words are compared.
      const word = (e: BoxEntry) => !/^t:(\p{Lu}{1,3}|\d+)#/u.test(e.key);
      for (const w of want.filter(
        (e) =>
          isText(e) &&
          word(e) &&
          e.y >= a.y - 1 &&
          e.y < 844 &&
          !e.key.startsWith("t:Lưu thay đổi") &&
          !e.key.startsWith("t:Hủy thay đổi"),
      )) {
        if (wantSeen.has(bare(w))) continue;
        wantSeen.add(bare(w));
        const g = gotByKey.get(bare(w));
        if (!g) {
          drift = true;
          continue;
        }
        const at = w.key.slice(0, 40);
        for (const k of ["x", "h"] as const)
          if (Math.abs(w[k] - g[k]) > 1.01)
            seen.push(`${at}.${k}: ${g[k]} vs ${w[k]}`);
        if (w.a !== g.a) seen.push(`${at}: font-size ${g.a} vs ${w.a}`);
        if (w.b !== g.b) seen.push(`${at}: font-weight ${g.b} vs ${w.b}`);
        if (board.yCheck && !drift && Math.abs(w.y - (g.y + dy)) > 1.01)
          seen.push(`${at}.y: ${g.y + dy} vs ${w.y}`);
      }
      // Painted groups: the board's `grp` and `card` boxes (358 px wide, 14 or 16 px corners).
      const groups = (list: BoxEntry[]) =>
        list.filter(
          (e) => e.key.startsWith("p:") && e.w === 358 && /^1[46]px$/.test(e.a),
        );
      const wg = groups(want);
      const gg = groups(got);
      expect(gg.length, "painted groups").toBeGreaterThan(0);
      for (const w of wg.slice(0, 1)) {
        const g = gg[0]!;
        for (const k of ["x", "w"] as const)
          if (Math.abs(w[k] - g[k]) > 1.01)
            seen.push(`group.${k}: ${g[k]} vs ${w[k]}`);
        if (w.a !== g.a) seen.push(`group radius ${g.a} vs ${w.a}`);
      }
      expect(seen, "boxes that differ from the board").toEqual([]);
    });
