import { createContext, useContext, useMemo, useState, type ReactNode } from "react";
import { prefKeys } from "../prefs";
import { readPref, writePref } from "../storage";
import { ThemeProvider } from "@mui/material/styles";
import CssBaseline from "@mui/material/CssBaseline";
import { makeTheme, type ThemeMode } from "../theme";

const STORAGE_KEY = prefKeys.theme;

const ThemeModeContext = createContext<{ mode: ThemeMode; toggle: () => void }>({
  mode: "light",
  toggle: () => undefined,
});

/** The user's light/dark preference (persisted per browser). */
// eslint-disable-next-line react-refresh/only-export-components
export function useThemeMode() {
  return useContext(ThemeModeContext);
}

export default function ThemeModeProvider({ children }: { children: ReactNode }) {
  // This initializer runs inside the provider that wraps the whole application, so an unguarded
  // throw here is a blank page rather than a forgotten preference.
  const [mode, setMode] = useState<ThemeMode>(() =>
    readPref(STORAGE_KEY) === "dark" ? "dark" : "light",
  );

  const value = useMemo(
    () => ({
      mode,
      toggle: () =>
        setMode((m) => {
          const next: ThemeMode = m === "light" ? "dark" : "light";
          writePref(STORAGE_KEY, next);
          return next;
        }),
    }),
    [mode],
  );

  const theme = useMemo(() => makeTheme(mode), [mode]);

  return (
    <ThemeModeContext.Provider value={value}>
      <ThemeProvider theme={theme}>
        <CssBaseline />
        {children}
      </ThemeProvider>
    </ThemeModeContext.Provider>
  );
}
