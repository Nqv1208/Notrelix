import { devicePreferences } from "../../src/shell/device-preferences";
import { SearchRoute } from "../../src/shell/screens/search-route";

export default function SearchScreen() {
  return <SearchRoute preferences={devicePreferences} />;
}
