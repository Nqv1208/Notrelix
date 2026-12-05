import React, {
  createContext,
  useCallback,
  useContext,
  useMemo,
  useState,
  type ReactNode,
} from "react";
import { useColorScheme } from "react-native";
import {
  DEFAULT_THEME_ID,
  SYSTEM_DARK_THEME_ID,
  buildTheme,
  type Theme,
  type ThemeId,
} from "./theme";

/** `system` follows the OS light/dark setting; otherwise a fixed board theme. */
export type ThemePreference = "system" | ThemeId;

export interface ThemeControls {
  readonly preference: ThemePreference;
  readonly setPreference: (preference: ThemePreference) => void;
}

const ThemeContext = createContext<Theme>(buildTheme(DEFAULT_THEME_ID));
const ControlsContext = createContext<ThemeControls>({
  preference: "system",
  setPreference: () => {},
});

export function resolveThemeId(
  preference: ThemePreference,
  systemScheme: "light" | "dark" | null | undefined,
): ThemeId {
  if (preference !== "system") return preference;
  return systemScheme === "dark" ? SYSTEM_DARK_THEME_ID : DEFAULT_THEME_ID;
}

export interface ThemeProviderProps {
  readonly children: ReactNode;
  /** Starting choice; defaults to following the system. */
  readonly initialPreference?: ThemePreference;
  /** Called when the preference changes (hosts persist it). */
  readonly onPreferenceChange?: (preference: ThemePreference) => void;
}

export function ThemeProvider({
  children,
  initialPreference = "system",
  onPreferenceChange,
}: ThemeProviderProps): React.ReactNode {
  const systemScheme = useColorScheme();
  const [preference, setPreferenceState] =
    useState<ThemePreference>(initialPreference);
  const setPreference = useCallback(
    (next: ThemePreference) => {
      setPreferenceState(next);
      onPreferenceChange?.(next);
    },
    [onPreferenceChange],
  );
  const theme = buildTheme(resolveThemeId(preference, systemScheme));
  const controls = useMemo(
    () => ({ preference, setPreference }),
    [preference, setPreference],
  );
  return (
    <ControlsContext.Provider value={controls}>
      <ThemeContext.Provider value={theme}>{children}</ThemeContext.Provider>
    </ControlsContext.Provider>
  );
}

/** The active native theme. Outside a provider it is Lam Notrelix. */
export function useTheme(): Theme {
  return useContext(ThemeContext);
}

export function useThemeControls(): ThemeControls {
  return useContext(ControlsContext);
}
