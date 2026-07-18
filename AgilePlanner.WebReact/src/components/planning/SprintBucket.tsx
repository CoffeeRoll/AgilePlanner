import { Button, Chip, Stack, Typography } from "@mui/material";
import CheckCircleIcon from "@mui/icons-material/CheckCircle";
import PlayArrowIcon from "@mui/icons-material/PlayArrow";
import { useGetCardsBySprintQuery } from "../../store/api";
import type { SprintDto } from "../../types";
import BucketShell, { type BucketProps } from "./BucketShell";

/**
 * One sprint's bucket on the planning page (or a dateless "board" when the project has
 * sprints disabled — only the labels differ). Collapsible; grows to fit its cards (the
 * sprints column itself scrolls).
 */
export default function SprintBucket({
  sprint,
  usesSprints,
  onActivate,
  onComplete,
  collapsed,
  onToggleCollapse,
  ...rest
}: BucketProps & {
  sprint: SprintDto;
  usesSprints: boolean;
  onActivate: () => void;
  onComplete: () => void;
  collapsed?: boolean;
  onToggleCollapse?: () => void;
}) {
  const { data: cards = [] } = useGetCardsBySprintQuery(sprint.id);
  const totalPoints = cards.reduce((sum, c) => sum + (c.storyPoints ?? 0), 0);
  const donePoints = cards.reduce((sum, c) => sum + (c.completedAt ? c.storyPoints ?? 0 : 0), 0);

  // Dateless "boards" never show a date range even if the underlying sprint carries one.
  const dates =
    usesSprints && (sprint.startDate || sprint.endDate)
      ? `${sprint.startDate ? new Date(sprint.startDate).toLocaleDateString() : "—"} → ${
          sprint.endDate ? new Date(sprint.endDate).toLocaleDateString() : "—"
        }`
      : null;

  return (
    <BucketShell
      title={
        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap">
          {sprint.isActive && <Chip size="small" color="warning" label="Active" />}
          <Typography fontWeight={600} sx={{ overflowWrap: "anywhere" }}>
            {sprint.name}
          </Typography>
        </Stack>
      }
      cards={cards}
      collapsible
      collapsed={collapsed}
      onToggleCollapse={onToggleCollapse}
      {...rest}
      subtitle={
        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap">
          <Typography variant="caption" color="text.secondary">
            {dates ? `${dates} · ` : ""}
            {donePoints}/{totalPoints} pts done
          </Typography>
        </Stack>
      }
      headerAction={
        rest.canEdit ? (
          <Stack direction="row" spacing={1}>
            {!sprint.isActive && (
              <Button size="small" variant="outlined" startIcon={<PlayArrowIcon />} onClick={onActivate}>
                Activate
              </Button>
            )}
            {sprint.isActive && (
              <Button size="small" variant="outlined" color="success" startIcon={<CheckCircleIcon />} onClick={onComplete}>
                Complete
              </Button>
            )}
          </Stack>
        ) : undefined
      }
    />
  );
}
