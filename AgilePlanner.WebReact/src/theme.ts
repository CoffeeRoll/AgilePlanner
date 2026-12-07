import { createTheme, type Theme } from "@mui/material/styles";
import { PHONE_QUERY } from "./hooks/useIsPhone";

export type ThemeMode = "light" | "dark";

// App-specific surface colors that must flip with the theme (MUI's grey.* tokens are static,
// which is why hardcoded grey backgrounds stayed white in dark mode).
declare module "@mui/material/styles" {
  interface Palette {
    board: { cell: string; bucket: string; highlight: string; flagged: string };
  }
  interface PaletteOptions {
    board?: { cell: string; bucket: string; highlight: string; flagged: string };
  }
}

/** Builds the app theme for the given mode (the user preference lives in ThemeModeProvider). */
export function makeTheme(mode: ThemeMode): Theme {
  return createTheme({
    palette: {
      mode,
      primary: { main: mode === "light" ? "#1b6ec2" : "#5ba0e0" },
      ...(mode === "light" ? { background: { default: "#f4f6f8" } } : {}),
      board:
        mode === "light"
          ? { cell: "#f5f5f5", bucket: "#fafafa", highlight: "#e7f1ff", flagged: "#fff8e1" }
          : { cell: "#22262b", bucket: "#1d2125", highlight: "#12395e", flagged: "rgba(255, 193, 7, 0.15)" },
    },
    shape: { borderRadius: 8 },
    typography: {
      fontFamily: `"Segoe UI", Roboto, "Helvetica Neue", Arial, sans-serif`,
    },
    components: {
      // Theme-aware scrollbars. `color-scheme` makes native scrollbars (and form controls)
      // follow the mode; the explicit rules give a consistent thin, translucent thumb that
      // reads on any surface in both light and dark. Translucent so it works over the varied
      // board/paper backgrounds without hardcoding per-surface colors.
      MuiCssBaseline: {
        styleOverrides: {
          ":root": { colorScheme: mode },
          "*": {
            scrollbarWidth: "thin",
            scrollbarColor: `${mode === "dark" ? "rgba(255,255,255,0.28)" : "rgba(0,0,0,0.28)"} transparent`,
          },
          "*::-webkit-scrollbar": { width: 12, height: 12 },
          "*::-webkit-scrollbar-track": { backgroundColor: "transparent" },
          "*::-webkit-scrollbar-thumb": {
            borderRadius: 8,
            border: "3px solid transparent",
            backgroundClip: "content-box",
            backgroundColor: mode === "dark" ? "rgba(255,255,255,0.28)" : "rgba(0,0,0,0.28)",
          },
          "*::-webkit-scrollbar-thumb:hover": {
            backgroundColor: mode === "dark" ? "rgba(255,255,255,0.42)" : "rgba(0,0,0,0.42)",
          },
          // Dragging by pointer (pointerDrag.ts). What can be dragged does not select its text,
          // as a `draggable` element did not, nor open the callout under a resting finger on iOS.
          // While something is dragged, nothing selects and the pointer says so everywhere.
          "[data-drag-source]": { userSelect: "none", WebkitUserSelect: "none", WebkitTouchCallout: "none" },
          "html[data-dragging]": { userSelect: "none", WebkitUserSelect: "none" },
          "html[data-dragging], html[data-dragging] *": { cursor: "grabbing !important" },
        },
      },
      // A finger needs about 44px (Specs/MobileLayout.md D7); a small icon button is about 30. Set
      // once here rather than at a hundred call sites, and only on a phone, either way up, so a
      // desktop keeps its density. The Autocomplete's own clear and open buttons sit inside a text
      // field and are left alone, since growing them would grow the field.
      MuiIconButton: {
        styleOverrides: {
          root: {
            [`@media ${PHONE_QUERY}`]: {
              "&:not(.MuiAutocomplete-clearIndicator):not(.MuiAutocomplete-popupIndicator)": {
                minWidth: 44,
                minHeight: 44,
              },
            },
          },
        },
      },
    },
  });
}
