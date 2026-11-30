import { Box, Button, MenuItem, Paper, Select, Stack, Tooltip, Typography } from "@mui/material";
import CheckIcon from "@mui/icons-material/Check";
import LoopIcon from "@mui/icons-material/Loop";
import PriorityHighIcon from "@mui/icons-material/PriorityHigh";
import DragHandleIcon from "@mui/icons-material/DragHandle";
import { BaseEdge, EdgeLabelRenderer, getBezierPath, type EdgeProps } from "@xyflow/react";
import { useTranslation } from "react-i18next";
import type { LinkStatus } from "../../dependencies/plan";
import type { LinkFlowEdge } from "./flowTypes";
import { useLinkColor } from "./linkColor";

const BADGE: Partial<Record<LinkStatus, typeof CheckIcon>> = {
  error: PriorityHighIcon,
  loop: LoopIcon,
  warning: DragHandleIcon,
  done: CheckIcon,
};

/**
 * One link on the dependency graph (Specs/DependencyGraph.md, "Arrows"). A problem carries a badge
 * at its middle as well as its color, so color is never the only cue. Selected, it opens a bar to
 * change its type or direction, or remove it.
 */
export default function LinkEdge(props: EdgeProps<LinkFlowEdge>) {
  const { id, sourceX, sourceY, targetX, targetY, sourcePosition, targetPosition, markerEnd, selected, data } = props;
  const { t } = useTranslation();
  const colorOf = useLinkColor();
  const [path, labelX, labelY] = getBezierPath({ sourceX, sourceY, sourcePosition, targetX, targetY, targetPosition });
  if (!data) return null;
  const { look, link } = data;
  const color = colorOf(look.status);
  const Badge = BADGE[look.status];
  const wide = look.status === "error" || look.status === "loop";

  return (
    <>
      <BaseEdge
        id={id}
        path={path}
        markerEnd={markerEnd}
        interactionWidth={18}
        style={{
          stroke: color,
          strokeWidth: selected ? 4 : wide ? 3 : look.status === "done" || look.status === "noOrder" ? 1.5 : 2,
          strokeDasharray: look.status === "loop" || look.symmetric ? "6 4" : undefined,
          opacity: data.dimmed ? 0.15 : 1,
        }}
      />
      <EdgeLabelRenderer>
        {Badge && !selected && !data.dimmed && (
          <Tooltip title={data.reason ?? data.text}>
            <Box
              className="nodrag nopan"
              sx={{
                position: "absolute",
                transform: `translate(-50%, -50%) translate(${labelX}px, ${labelY}px)`,
                pointerEvents: "all",
                width: 20,
                height: 20,
                borderRadius: "50%",
                bgcolor: color,
                color: "common.white",
                display: "flex",
                alignItems: "center",
                justifyContent: "center",
              }}
            >
              <Badge sx={{ fontSize: 14 }} />
            </Box>
          </Tooltip>
        )}
        {selected && (
          <Paper
            elevation={6}
            className="nodrag nopan"
            sx={{
              position: "absolute",
              transform: `translate(-50%, -50%) translate(${labelX}px, ${labelY}px)`,
              pointerEvents: "all",
              px: 1,
              py: 0.5,
              zIndex: 10,
            }}
          >
            <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
              <Typography variant="body2" sx={{ whiteSpace: "nowrap" }}>
                {data.text}
              </Typography>
              {data.canChange && (
                <>
                  <Select
                    size="small"
                    value={`${link.linkTypeId}:out`}
                    onChange={(e) => data.onChange(link.id, String(e.target.value))}
                    inputProps={{ "aria-label": t("dependencies.link.type") }}
                    sx={{ fontSize: 13, minWidth: 150 }}
                  >
                    {data.options.map((option) => (
                      <MenuItem key={option.key} value={option.key}>
                        {option.label}
                      </MenuItem>
                    ))}
                  </Select>
                  {!look.symmetric && (
                    <Button size="small" onClick={() => data.onChange(link.id, `${link.linkTypeId}:in`)}>
                      {t("dependencies.link.reverse")}
                    </Button>
                  )}
                  <Button size="small" color="error" onClick={() => data.onRemove(link.id)}>
                    {t("dependencies.link.remove")}
                  </Button>
                </>
              )}
            </Stack>
            {data.reason && (
              <Typography variant="caption" sx={{ display: "block", color, maxWidth: 420 }}>
                {data.reason}
              </Typography>
            )}
          </Paper>
        )}
      </EdgeLabelRenderer>
    </>
  );
}
