import type { ReactNode } from "react";
import { Box } from "@mui/material";

/**
 * Animated expand/collapse for arbitrary content. Uses the CSS grid 0fr->1fr transition, so
 * it animates to the content's natural height without measuring it (works for dynamic
 * lists), and the inner wrapper clips with overflow:clip - NOT hidden - because a hidden
 * overflow would turn the wrapper into a scroll container and break position:sticky
 * children (the timeline's pinned label column). Content stays mounted while collapsed;
 * visibility keeps it out of tab order and hit testing, switching only after the height
 * animation finishes.
 */
export default function Expandable({ open, children }: { open: boolean; children: ReactNode }) {
  return (
    <Box
      sx={{
        display: "grid",
        gridTemplateRows: open ? "1fr" : "0fr",
        transition: "grid-template-rows 200ms ease",
        minHeight: 0,
      }}
    >
      <Box
        sx={{
          overflow: "clip",
          minHeight: 0,
          display: "flex",
          flexDirection: "column",
          visibility: open ? "visible" : "hidden",
          transition: "visibility 200ms",
        }}
      >
        {children}
      </Box>
    </Box>
  );
}
