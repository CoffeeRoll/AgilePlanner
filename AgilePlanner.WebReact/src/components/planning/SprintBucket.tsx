import { Button, Chip, IconButton, Stack, Tooltip, Typography } from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import CheckCircleIcon from "@mui/icons-material/CheckCircle";
import EditIcon from "@mui/icons-material/Edit";
import PlayArrowIcon from "@mui/icons-material/PlayArrow";
import { useGetCardsBySprintQuery } from "../../store/api";
import type { SprintDto } from "../../types";
import ExportBucketMenu from "../transfer/ExportBucketMenu";
import BucketShell, { type BucketProps } from "./BucketShell";
import { formatDate } from "../../format";
import { parseDay } from "../timeline/dates";

/**
 * One sprint's bucket on the planning page (or a dateless "board" when the project has
 * sprints disabled - only the labels differ). Collapsible; grows to fit its cards (the
 * sprints column itself scrolls).
 */
export default function SprintBucket({
  sprint,
  usesSprints,
  onActivate,
  onComplete,
  onEdit,
  onQuickAdd,
  collapsed,
  onToggleCollapse,
  ...rest
}: BucketProps & {
  sprint: SprintDto;
  usesSprints: boolean;
  onActivate: () => void;
  onComplete: () => void;
  /** Opens the sprint editor (name, goal, dates) - admins only, like the epic edit button. */
  onEdit?: () => void;
  /** Opens the quick-add dialog with this sprint as the destination. */
  onQuickAdd?: () => void;
  collapsed?: boolean;
  onToggleCollapse?: () => void;
}) {
  const { data: cards = [] } = useGetCardsBySprintQuery(sprint.id);
  const totalPoints = cards.reduce((sum, c) => sum + (c.storyPoints ?? 0), 0);
  const donePoints = cards.reduce((sum, c) => sum + (c.completedAt ? c.storyPoints ?? 0 : 0), 0);

  // Dateless "boards" never show a date range even if the underlying sprint carries one.
  const dates =
    usesSprints && (sprint.startDate || sprint.endDate)
      ? `${sprint.startDate ? formatDate(parseDay(sprint.startDate)) : "-"} → ${
          sprint.endDate ? formatDate(parseDay(sprint.endDate)) : "-"
        }`
      : null;

  return (
    <BucketShell
      title={
        <Stack
          direction="row"
          spacing={1}
          sx={{
            alignItems: "center",
            flexWrap: "wrap"
          }}>
          {sprint.isActive && <Chip size="small" color="warning" label="Active" />}
          <Typography
            sx={{
              fontWeight: 600,
              overflowWrap: "anywhere"
            }}>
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
        <Stack
          direction="row"
          spacing={1}
          sx={{
            alignItems: "center",
            flexWrap: "wrap"
          }}>
          <Typography variant="caption" sx={{
            color: "text.secondary"
          }}>
            {dates ? `${dates} · ` : ""}
            {donePoints}/{totalPoints} pts done
          </Typography>
        </Stack>
      }
      headerAction={
        <Stack direction="row" spacing={0.5} sx={{
          alignItems: "center"
        }}>
          {/* Export needs read only, so it is offered whether or not this person can plan. */}
          <ExportBucketMenu
            projectId={sprint.projectId}
            label={sprint.name}
            scope={{ kind: "sprint", sprintId: sprint.id }}
          />
          {rest.canEdit && (
            <>
            {onEdit && (
              <Tooltip title={usesSprints ? "Edit sprint" : "Edit board"}>
                <IconButton size="small" onClick={onEdit} aria-label="Edit sprint">
                  <EditIcon fontSize="inherit" />
                </IconButton>
              </Tooltip>
            )}
            {/* New capability rather than a replacement: there was previously no way to create
                a card straight into a sprint, only to add it to the backlog and drag it. */}
            {onQuickAdd && (
              <Tooltip title={usesSprints ? "Add an item to this sprint" : "Add an item to this board"}>
                <IconButton size="small" onClick={onQuickAdd} aria-label="Add an item to this sprint">
                  <AddIcon fontSize="inherit" />
                </IconButton>
              </Tooltip>
            )}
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
            </>
          )}
        </Stack>
      }
    />
  );
}
