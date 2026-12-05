import type { SessionSnapshot } from "@notrelix/runtime-mobile";

/** Where the person belongs: the loader while the session restores, the sign-in, or the app. */
export type SessionRoute = "bootstrap" | "auth" | "app";

export const routeForSession = (
  session: Pick<SessionSnapshot, "status">,
): SessionRoute =>
  session.status === "restoring"
    ? "bootstrap"
    : session.status === "signedIn"
      ? "app"
      : "auth";
