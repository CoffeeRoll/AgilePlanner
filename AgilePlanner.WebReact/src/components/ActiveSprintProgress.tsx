import { Box, LinearProgress, Typography } from "@mui/material";
import { useGetCardsBySprintQuery } from "../store/api";
import type { SprintDto } from "../types";
import { formatDate } from "../format";
import { parseDay } from "./timeline/dates";

/** Compact points-progress line for a sprint (fetches the sprint's cards). */
export default function ActiveSprintProgress({ sprint }: { sprint: SprintDto }) {
  const { data: cards = [] } = useGetCardsBySprintQuery(sprint.id);
  const total = cards.reduce((s, c) => s + (c.storyPoints ?? 0), 0);
  const done = cards.reduce((s, c) => s + (c.completedAt ? c.storyPoints ?? 0 : 0), 0);
  const pct = total > 0 ? (done / total) * 100 : 0;

  return (
    <Box>
      <Typography variant="caption" sx={{
        color: "text.secondary"
      }}>
        Active sprint: <b>{sprint.name}</b>
        {sprint.endDate ? ` · ends ${formatDate(parseDay(sprint.endDate))}` : ""}
      </Typography>
      <LinearProgress variant="determinate" value={pct} sx={{ my: 0.5, height: 6, borderRadius: 3 }} />
      <Typography variant="caption" sx={{
        color: "text.secondary"
      }}>
        {done}/{total} pts done · {cards.length} item{cards.length === 1 ? "" : "s"}
      </Typography>
    </Box>
  );
}
