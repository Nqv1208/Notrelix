import { expect, type Page } from "@playwright/test";

/** Waits until the list's scroll box has not moved or grown for three reads: a room still opening has not settled. */
async function listSettled(page: Page) {
  const log = page.getByRole("log");
  let last = "";
  let same = 0;
  for (let read = 0; read < 50 && same < 3; read += 1) {
    const now = await log.evaluate(
      (el) => `${el.scrollTop}|${el.scrollHeight}`,
    );
    same = now === last ? same + 1 : 0;
    last = now;
    await page.waitForTimeout(200);
  }
}

/**
 * A room opens at its first unread message, and only the rows near the view are in the page. Checks that act on the newest
 * messages go there first, through the jump control, and wait for the list to settle. The control shows only once the room has
 * opened, so the room settles first (a slower engine is still opening when a fixed wait ends), and the list must end at its
 * bottom, where the newest row is.
 */
export async function toNewest(page: Page) {
  await listSettled(page);
  const jump = page.getByRole("button", {
    name: /^(Jump to latest|Xem tin mới nhất)$/,
  });
  if (await jump.isVisible()) await jump.click();
  await expect(jump).toBeHidden();
  await listSettled(page);
  // The scroller is `flex-col-reverse`: `scrollTop` is 0 at the newest row.
  await expect
    .poll(() => page.getByRole("log").evaluate((el) => el.scrollTop))
    .toBeGreaterThanOrEqual(-2);
}
