import { useTheme } from "@mui/material";
import type { LinkStatus } from "../../dependencies/plan";

/** The color of a link, by its status; shared with the arrowhead the page sets. */
export function useLinkColor(): (status: LinkStatus) => string {
  const theme = useTheme();
  return (status) => {
    switch (status) {
      case "error":
      case "loop":
        return theme.palette.error.main;
      case "warning":
        return theme.palette.warning.main;
      case "done":
        return theme.palette.success.main;
      case "noOrder":
        return theme.palette.text.disabled;
      default:
        return theme.palette.text.secondary;
    }
  };
}
