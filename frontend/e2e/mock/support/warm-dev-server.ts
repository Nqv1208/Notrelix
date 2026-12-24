import { chromium, type FullConfig } from "@playwright/test";

const WORKSPACE = "/workspaces/mock-workspace-primary";
/** One page of each area with route code of its own: home, Board, Docs, a Space, chat, account. */
const PAGES = [
  WORKSPACE,
  `${WORKSPACE}/boards/mock-board-erp`,
  `${WORKSPACE}/docs/mock-doc-invoice-process`,
  `${WORKSPACE}/spaces/mock-space-engineering`,
  `${WORKSPACE}/chat`,
  `${WORKSPACE}/account/profile`,
];

/**
 * The dev server answers `/` at once but compiles a module only when a page first asks for it, so the first tests of
 * a run paid for compiling the app and, on a busy machine, missed the 5 s wait for their first heading, whichever
 * spec they were. Opening one page per area here pays for that before any test is timed. A page that does not open
 * is only reported: the specs that need it say what is wrong.
 */
export default async function warmDevServer(config: FullConfig) {
  const baseURL = config.projects[0]?.use.baseURL;
  const browser = await chromium.launch();
  for (const path of PAGES) {
    const page = await browser.newPage({ baseURL });
    try {
      await page.goto(path, { waitUntil: "networkidle", timeout: 120_000 });
    } catch (error) {
      console.warn(`[mock e2e] warm-up could not open ${path}:`, error);
    }
    await page.close();
  }
  await browser.close();
}
