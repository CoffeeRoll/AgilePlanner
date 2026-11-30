import { Box, Typography } from "@mui/material";
import type { NodeProps } from "@xyflow/react";
import type { LaneFlowNode } from "./flowTypes";

/**
 * A sprint's column behind the cards in the Sprint lanes layout. It pans and zooms with the graph,
 * and cannot be picked up or selected.
 */
export default function LaneNode({ data }: NodeProps<LaneFlowNode>) {
  return (
    <Box
      sx={{
        width: data.width,
        height: data.height,
        borderRadius: 2,
        bgcolor: data.current ? "action.selected" : "action.hover",
        border: 1,
        borderColor: "divider",
        pointerEvents: "none",
      }}
    >
      <Typography variant="subtitle2" sx={{ px: 2, pt: 1.25, color: "text.secondary" }}>
        {data.label}
      </Typography>
    </Box>
  );
}
