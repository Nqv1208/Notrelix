import type { ThemePreference } from "@notrelix/ui-mobile";
import { THEME_IDS } from "@notrelix/ui-mobile";
import { TAB_NAMES, type TabName } from "./tabs-model";

/** What the app remembers between launches. Small, local, not secret. */
export interface ShellPreferences {
  readonly theme: ThemePreference;
  /** Own colour set is chosen only while the company default is switched off. */
  readonly useCompanyDefault: boolean;
  readonly activeWorkspaceId: string | null;
  readonly lastTab: Readonly<Record<string, TabName>>;
  readonly recentSearches: readonly string[];
}

export const DEFAULT_PREFERENCES: ShellPreferences = {
  theme: "system",
  useCompanyDefault: true,
  activeWorkspaceId: null,
  lastTab: {},
  recentSearches: [],
};

export interface PreferencesStore {
  read(): ShellPreferences;
  write(patch: Partial<ShellPreferences>): ShellPreferences;
}

const isTheme = (value: unknown): value is ThemePreference =>
  value === "system" || THEME_IDS.includes(value as never);
const isTab = (value: unknown): value is TabName =>
  TAB_NAMES.includes(value as never);

/** Reads whatever a file holds into a valid shape; anything unreadable falls back to the defaults. */
export function parsePreferences(raw: string | null): ShellPreferences {
  if (!raw) return DEFAULT_PREFERENCES;
  try {
    const data = JSON.parse(raw) as Record<string, unknown>;
    const lastTab: Record<string, TabName> = {};
    if (data.lastTab && typeof data.lastTab === "object") {
      for (const [id, tab] of Object.entries(data.lastTab)) {
        if (isTab(tab)) lastTab[id] = tab;
      }
    }
    return {
      theme: isTheme(data.theme) ? data.theme : DEFAULT_PREFERENCES.theme,
      useCompanyDefault:
        typeof data.useCompanyDefault === "boolean"
          ? data.useCompanyDefault
          : DEFAULT_PREFERENCES.useCompanyDefault,
      activeWorkspaceId:
        typeof data.activeWorkspaceId === "string"
          ? data.activeWorkspaceId
          : null,
      lastTab,
      recentSearches: Array.isArray(data.recentSearches)
        ? data.recentSearches
            .filter((s): s is string => typeof s === "string")
            .slice(0, 8)
        : [],
    };
  } catch {
    return DEFAULT_PREFERENCES;
  }
}

/** A store over a text slot; `readText`/`writeText` are the file on a device and a variable in tests. */
export function createPreferencesStore(slot: {
  readText(): string | null;
  writeText(text: string): void;
}): PreferencesStore {
  let current: ShellPreferences | null = null;
  return {
    read() {
      current ??= parsePreferences(slot.readText());
      return current;
    },
    write(patch) {
      const next = { ...this.read(), ...patch };
      current = next;
      try {
        slot.writeText(JSON.stringify(next));
      } catch {
        // The choice still holds for this launch; it is just not kept.
      }
      return next;
    },
  };
}

export interface AppearanceState {
  readonly theme: ThemePreference;
  readonly useCompanyDefault: boolean;
}

/** The colour set in force: the company default wins while it is on, and "system" follows the phone. */
export function effectivePreference(state: AppearanceState): ThemePreference {
  return state.useCompanyDefault ? "system" : state.theme;
}
