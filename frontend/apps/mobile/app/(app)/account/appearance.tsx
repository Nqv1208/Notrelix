import { devicePreferences } from "../../../src/shell/device-preferences";
import { AppearanceRoute } from "../../../src/shell/screens/account-routes";

export default function AppearanceScreen() {
  return <AppearanceRoute preferences={devicePreferences} />;
}
