import { devicePreferences } from "../../../src/shell/device-preferences";
import { AccountRoute } from "../../../src/shell/screens/account-routes";

export default function AccountScreen() {
  return <AccountRoute preferences={devicePreferences} />;
}
