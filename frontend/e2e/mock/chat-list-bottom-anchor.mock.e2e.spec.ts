import { expect, test, type Page } from "@playwright/test";
import {
  OTHER_MEMBER,
  ROOM,
  TOLERANCE_PX,
  atNewest,
  openFilledRoom,
  pick,
  startTrace,
  stopTrace,
  type Host,
  type Sample,
} from "./support/chat-list-trace";

// The message list is bottom-anchored (a column-reverse scroller): a row or the typing bubble added at the end only grows
// the content above the end, so the scroll offset never changes, no scroll event fires and macOS shows no scrollbar.
// The anchored message is sampled every frame together with the scroll offset.

type Ephemeral = {
  __notrelixMockRealtime?: {
    deliverEphemeral(event: {
      kind: "typing";
      channelId: string;
      userId: string;
      expiresInMs: number;
    }): void;
  };
  __scrolls?: number;
};

test.beforeEach(async ({ page }) => {
  await openFilledRoom(page);
  await atNewest(page);
  await page.evaluate(() => {
    const host = globalThis as unknown as Ephemeral;
    host.__scrolls = 0;
    document
      .querySelector("[role=log]")!
      .addEventListener("scroll", () => (host.__scrolls! += 1));
  });
});

const scrolls = (page: Page) =>
  page.evaluate(() => (globalThis as unknown as Ephemeral).__scrolls);

function expectNoScroll(samples: Sample[]) {
  expect(samples.length).toBeGreaterThan(5);
  for (const sample of samples) expect(sample.st).toBe(0);
}

test("a message I send is appended with no scroll", async ({ page }) => {
  await startTrace(page, await pick(page, "above"));
  const composer = page.getByRole("combobox", {
    name: /^(Message #random|Tin nhắn tới #random)$/,
  });
  await composer.fill("Own send, anchored");
  await composer.press("Enter");
  await expect(
    page.getByRole("log").getByText("Own send, anchored"),
  ).toBeVisible();
  await expect(page.getByTestId("chat-pending-message")).toHaveCount(0, {
    timeout: 20_000,
  });
  await page.waitForTimeout(600);
  expectNoScroll(await stopTrace(page));
  expect(await scrolls(page)).toBe(0);
});

test("a message I receive is appended with no scroll", async ({ page }) => {
  await startTrace(page, await pick(page, "above"));
  await page.evaluate(
    ([space, author]) =>
      (globalThis as unknown as Host).__notrelixMockInjectChat!(
        String(space),
        String(author),
        "Incoming, anchored",
      ),
    [ROOM, OTHER_MEMBER] as const,
  );
  await expect(
    page.getByRole("log").getByText("Incoming, anchored"),
  ).toBeVisible();
  await page.waitForTimeout(600);
  expectNoScroll(await stopTrace(page));
  expect(await scrolls(page)).toBe(0);
});

test("the typing bubble opens and closes with earlier messages back where they were and no scroll", async ({
  page,
}) => {
  const typing = (expiresInMs: number) =>
    page.evaluate(
      ([channelId, userId, expiry]) =>
        (
          globalThis as unknown as Ephemeral
        ).__notrelixMockRealtime!.deliverEphemeral({
          kind: "typing",
          channelId: String(channelId),
          userId: String(userId),
          expiresInMs: Number(expiry),
        }),
      [ROOM, OTHER_MEMBER, expiresInMs] as const,
    );
  await startTrace(page, await pick(page, "above"));
  await page.waitForTimeout(200);
  await typing(30_000);
  await expect(page.getByTestId("chat-typing-bubble")).toHaveAttribute(
    "data-state",
    "open",
  );
  await page.waitForTimeout(300);
  await typing(0);
  await expect(page.getByTestId("chat-typing-bubble")).toHaveCount(0);
  await page.waitForTimeout(300);
  const samples = await stopTrace(page);
  expectNoScroll(samples);
  const tops = samples.flatMap((s) => (s.top === null ? [] : [s.top]));
  // It moved up while the bubble was open, and ended exactly where it started.
  expect(Math.min(...tops)).toBeLessThan(tops[0]! - 20);
  expect(Math.abs(tops.at(-1)! - tops[0]!)).toBeLessThanOrEqual(TOLERANCE_PX);
  expect(await scrolls(page)).toBe(0);
});

test("a reader in the history keeps their message when a row arrives, and gets the jump control", async ({
  page,
}) => {
  await page.getByRole("log").evaluate((el) => {
    el.scrollTop -= 900;
  });
  await page.waitForTimeout(600);
  await startTrace(page, await pick(page));
  await page.evaluate(
    ([space, author]) =>
      (globalThis as unknown as Host).__notrelixMockInjectChat!(
        String(space),
        String(author),
        "Incoming, reader above",
      ),
    [ROOM, OTHER_MEMBER] as const,
  );
  await page.waitForTimeout(800);
  const tops = (await stopTrace(page)).flatMap((s) =>
    s.top === null ? [] : [s.top],
  );
  expect(Math.max(...tops) - Math.min(...tops)).toBeLessThanOrEqual(
    TOLERANCE_PX,
  );
  await expect(
    page.getByRole("button", { name: /^(Jump to latest|Xem tin mới nhất)/ }),
  ).toBeVisible();
});
