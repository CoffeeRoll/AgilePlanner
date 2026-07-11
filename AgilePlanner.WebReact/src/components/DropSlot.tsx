import type { DragEvent } from "react";
import { Box } from "@mui/material";

interface Props {
  /** Match the height of the cards in the list so the gap previews the landing size. */
  height?: number;
  onDropHere: () => void;
}

/**
 * Insertion placeholder shown while dragging: opens a gap in the list at the exact spot
 * the dragged card will land, pushing the cards below it out of the way.
 */
export default function DropSlot({ height = 44, onDropHere }: Props) {
  return (
    <Box
      onDragOver={(e: DragEvent) => {
        // Claim the hover so the gap doesn't jump away while the cursor is inside it.
        e.preventDefault();
        e.stopPropagation();
      }}
      onDrop={(e: DragEvent) => {
        e.stopPropagation();
        onDropHere();
      }}
      sx={{
        height,
        mb: 0.75,
        borderRadius: 1,
        border: (t) => `2px dashed ${t.palette.primary.main}`,
        bgcolor: "board.highlight",
      }}
    />
  );
}
