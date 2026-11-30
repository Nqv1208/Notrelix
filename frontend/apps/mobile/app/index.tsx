import { Redirect } from "expo-router";
import { LoadingScreen } from "../src/session/loading-screen";
import { routeForSession } from "../src/session/session-gate";
import { useSession } from "../src/session/use-session";

/** Where every launch starts: the loader while the session restores, then the sign-in or the app. */
export default function BootstrapRoute() {
  const route = routeForSession(useSession());
  if (route === "bootstrap") return <LoadingScreen label="Đang mở Notrelix" />;
  return <Redirect href={route === "app" ? "/workspaces" : "/sign-in"} />;
}
