import { useState } from "react";
import { Button, Chip, IconButton, LinearProgress, Stack, TextField, Tooltip, Typography } from "@mui/material";
import EditIcon from "@mui/icons-material/Edit";
import type { CardDto } from "../../types";
import { cardRef } from "../../labels";
import ExportBucketMenu from "../transfer/ExportBucketMenu";
import BucketShell, { type BucketProps } from "./BucketShell";

export interface EpicBucketProps extends BucketProps {
  epic: CardDto;
  cards: CardDto[];
  /** Drop landed on a card. Return true when handled (reorder) to stop the bucket drop. */
  onDropOnCard?: (target: CardDto) => boolean;
  onEditEpic?: () => void;
  onAddTask?: (title: string) => void;
  /** Controlled collapse (see BucketShell); omit both for the internal-state fallback. */
  collapsed?: boolean;
  onToggleCollapse?: () => void;
}

/**
 * One epic's bucket: header with the epic chip + progress bar, the standard card rows (epic
 * variant), and an add-task footer. A thin wrapper over BucketShell - the drag/reorder
 * machinery lives there.
 */
export default function EpicBucket({
  epic, cards, onDropOnCard, onEditEpic, onAddTask, collapsed, onToggleCollapse, ...rest
}: EpicBucketProps) {
  const [newTitle, setNewTitle] = useState("");

  // Full list drives the progress bar; BucketShell filters what's shown.
  const totalPoints = cards.reduce((s, c) => s + (c.storyPoints ?? 0), 0);
  const donePoints = cards.reduce((s, c) => s + (c.completedAt ? c.storyPoints ?? 0 : 0), 0);
  const pct = totalPoints > 0 ? (donePoints / totalPoints) * 100 : 0;

  const add = () => {
    if (!newTitle.trim() || !onAddTask) return;
    onAddTask(newTitle.trim());
    setNewTitle("");
  };

  return (
    <BucketShell
      cards={cards}
      collapsible
      collapsed={collapsed}
      onToggleCollapse={onToggleCollapse}
      onDropOnCard={onDropOnCard}
      rowVariant="epic"
      emptyNoun="tasks"
      // Dragging an epic member shows the "remove from epic" strip above the buckets, which
      // shifts layout - the deferred drag start keeps the browser from cancelling the drag.
      deferDragStart
      hideFooterWhenCollapsed
      {...rest}
      title={
        <Stack
          direction="row"
          spacing={1}
          sx={{
            alignItems: "center",
            flexWrap: "wrap"
          }}>
          <Chip
            size="small"
            color={epic.color ? undefined : "primary"}
            label={cardRef(epic)}
            sx={epic.color ? { bgcolor: epic.color, color: "#fff" } : undefined}
          />
          <Typography
            sx={{
              fontWeight: 600,
              overflowWrap: "anywhere"
            }}>
            {epic.title}
          </Typography>
        </Stack>
      }
      // Matches the sprint bucket: a compact icon action in the header, not a text button
      // competing with the title.
      headerAction={
        <Stack direction="row" spacing={0.5} sx={{ alignItems: "center" }}>
          <ExportBucketMenu
            projectId={epic.projectId}
            label={epic.title}
            scope={{ kind: "epic", epicId: epic.id }}
          />
          {onEditEpic && (
            <Tooltip title="Edit epic">
              <IconButton size="small" onClick={onEditEpic} aria-label="Edit epic">
                <EditIcon fontSize="inherit" />
              </IconButton>
            </Tooltip>
          )}
        </Stack>
      }
      subtitle={
        <Stack
          direction="row"
          spacing={1}
          sx={{
            alignItems: "center",
            maxWidth: 420
          }}>
          <LinearProgress variant="determinate" value={pct} sx={{ flexGrow: 1, height: 6, borderRadius: 3 }} />
          <Typography
            variant="caption"
            sx={{
              color: "text.secondary",
              whiteSpace: "nowrap"
            }}>
            {donePoints}/{totalPoints} pts · {cards.length} item{cards.length === 1 ? "" : "s"}
          </Typography>
        </Stack>
      }
      footer={
        rest.canEdit && onAddTask ? (
          <Stack direction="row" spacing={1} sx={{
            mt: 1.5
          }}>
            <TextField
              size="small"
              fullWidth
              placeholder="Add a task to this epic"
              value={newTitle}
              onChange={(e) => setNewTitle(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === "Enter") add();
              }}
            />
            <Button variant="outlined" disabled={!newTitle.trim()} onClick={add}>
              Add
            </Button>
          </Stack>
        ) : undefined
      }
    />
  );
}
