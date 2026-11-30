import { File, Paths } from "expo-file-system";
import { createPreferencesStore } from "./preferences-storage";

const file = new File(Paths.document, "notrelix-preferences.json");

/** The app's preferences kept in one small file in app storage. */
export const devicePreferences = createPreferencesStore({
  readText: () => (file.exists ? file.textSync() : null),
  writeText: (text) => {
    if (!file.exists) file.create({ intermediates: true });
    file.write(text);
  },
});
