import { Redirect, Stack } from "expo-router";
import { LoadingScreen } from "../../src/session/loading-screen";
import { routeForSession } from "../../src/session/session-gate";
import { useSession } from "../../src/session/use-session";

/** Everything behind the sign-in: a signed-out person (or one whose session expired) goes back to it. */
export default function AppLayout() {
  const route = routeForSession(useSession());
  if (route === "bootstrap") return <LoadingScreen label="Đang mở Notrelix" />;
  if (route === "auth") return <Redirect href="/sign-in" />;
  return <Stack screenOptions={{ headerShown: false }} />;
}
