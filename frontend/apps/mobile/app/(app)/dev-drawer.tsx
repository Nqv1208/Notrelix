import { useEffect } from "react";
import { useLocalSearchParams } from "expo-router";
import { useDrawer } from "../../src/shell/drawer-context";

/** Development only: opens the workspace drawer over the current screen (`?panel=all` for the summary), for screenshots. */
export default function DrawerPreview() {
  const { panel } = useLocalSearchParams<{ panel?: string }>();
  const { openDrawer } = useDrawer();
  useEffect(() => {
    if (__DEV__) openDrawer(panel === "all" ? "all" : "workspace");
  }, [panel, openDrawer]);
  return null;
}
