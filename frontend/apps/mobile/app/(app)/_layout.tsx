import { devicePreferences } from "../../src/shell/device-preferences";
import { ShellFrame } from "../../src/shell/shell-frame";

/** Everything behind the sign-in; a signed-out person is sent to it. */
export default function AppLayout() {
  return <ShellFrame preferences={devicePreferences} />;
}
