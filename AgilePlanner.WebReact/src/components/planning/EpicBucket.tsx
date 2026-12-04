import { Box, Chip, IconButton, LinearProgress, Stack, Tooltip, Typography } from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import DragIndicatorIcon from "@mui/icons-material/DragIndicator";
import EditIcon from "@mui/icons-material/Edit";
import { useTranslation } from "react-i18next";
import type { CardDto } from "../../types";
import { cardRef } from "../../labels";
import { cardColor, readableText } from "../../cardColors";
import ExportBucketMenu from "../transfer/ExportBucketMenu";
import { ShowDependenciesButton } from "../dependencies/DependencyShortcuts";
import BucketShell, { type BucketProps } from "./BucketShell";

export interface EpicBucketProps extends BucketProps {
  epic: CardDto;
  cards: CardDto[];
  /** The work under the container at any depth, which its progress bar counts. Defaults to the
   * cards in the bucket. */
  work?: CardDto[];
  /** Drop landed on a card. Return true when handled (reorder) to stop the bucket drop. */
  onDropOnCard?: (target: CardDto) => boolean;
  onEditEpic?: () => void;
  /** Opens the quick-add dialog with this epic as the destination. */
  onQuickAdd?: () => void;
  /** Controlled collapse (see BucketShell); omit both for the internal-state fallback. */
  collapsed?: boolean;
  onToggleCollapse?: () => void;
}

/**
 * One epic's bucket: header with the epic chip + progress bar and the standard card rows (epic
 * variant). A thin wrapper over BucketShell - the drag/reorder machinery lives there.
 */
export default function EpicBucket({
  epic, cards, work = cards, onDropOnCard, onEditEpic, onQuickAdd, collapsed, onToggleCollapse, ...rest
}: EpicBucketProps) {
  const { t } = useTranslation();
  // The work under it drives the progress bar; BucketShell filters what's shown.
  const totalPoints = work.reduce((s, c) => s + (c.storyPoints ?? 0), 0);
  const donePoints = work.reduce((s, c) => s + (c.completedAt ? c.storyPoints ?? 0 : 0), 0);
  const pct = totalPoints > 0 ? (donePoints / totalPoints) * 100 : 0;

  return (
    <BucketShell
      cards={cards}
      collapsible
      collapsed={collapsed}
      onToggleCollapse={onToggleCollapse}
      onDropOnCard={onDropOnCard}
      rowVariant="epic"
      emptyKind="tasks"
      // Dragging an epic member shows the "remove from epic" strip above the buckets, which
      // shifts layout - the deferred drag start keeps the browser from cancelling the drag.
      deferDragStart
      hideFooterWhenCollapsed
      {...rest}
      label={epic.title}
      title={
        <Stack
          direction="row"
          spacing={1}
          sx={{
            alignItems: "center",
            flexWrap: "wrap"
          }}>
          {/* A plannable container is planned by dragging it onto a sprint, which moves the open
              work under it (Specs/CardHierarchy.md, "Planning a container"). */}
          {epic.plannable && rest.canEdit && (
            <Tooltip title={t("planning.plan.drag")}>
              <Box
                component="span"
                draggable
                role="img"
                aria-label={t("planning.plan.drag")}
                onDragStart={() => setTimeout(() => rest.setDragged(epic), 0)}
                onDragEnd={() => rest.setDragged(null)}
                sx={{ display: "inline-flex", cursor: "grab", color: "text.secondary" }}
              >
                <DragIndicatorIcon fontSize="small" />
              </Box>
            </Tooltip>
          )}
          <Chip
            size="small"
            label={cardRef(epic)}
            sx={{ bgcolor: cardColor(epic), color: readableText(cardColor(epic)) }}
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
          <ShowDependenciesButton projectId={epic.projectId} scope={{ kind: "container", id: epic.id }} />
          <ExportBucketMenu
            projectId={epic.projectId}
            label={epic.title}
            scope={{ kind: "epic", epicId: epic.id }}
          />
          {onEditEpic && (
            <Tooltip title={t("planning.epic.edit")}>
              <IconButton size="small" onClick={onEditEpic} aria-label={t("planning.epic.edit")}>
                <EditIcon fontSize="inherit" />
              </IconButton>
            </Tooltip>
          )}
          {rest.canEdit && onQuickAdd && (
            <Tooltip title={t("planning.epic.add")}>
              <IconButton size="small" onClick={onQuickAdd} aria-label={t("planning.epic.add")}>
                <AddIcon fontSize="inherit" />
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
            {t("planning.epic.points", { done: donePoints, total: totalPoints })} · {t("planning.items", { count: work.length })}
          </Typography>
        </Stack>
      }
    />
  );
}
