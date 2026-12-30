import type { Page } from "@playwright/test";

/**
 * The mock world starts with a live session, and a document opened on /sign-in forwards a live
 * session to Home. The pre-login pages are measured from a signed-out start: the mock backend
 * reads this key once at boot (mock only, nothing in the production auth path). The page a provider
 * sends the browser back to starts signed in: the backend has set the session before it redirects there.
 */
export async function startSignedOut(page: Page) {
  await page.addInitScript(() => {
    try {
      if (window.location.pathname === "/auth/callback")
        window.localStorage.removeItem("notrelix-mock-signed-out");
      else window.localStorage.setItem("notrelix-mock-signed-out", "1");
    } catch {
      // Private mode: the world starts signed in.
    }
  });
}
