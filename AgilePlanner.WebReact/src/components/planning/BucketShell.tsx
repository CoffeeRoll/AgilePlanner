import { Fragment, useState, type ReactNode } from "react";
import { useNavigate } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { Box, Chip, IconButton, Paper, Stack, Typography } from "@mui/material";
import ExpandLessIcon from "@mui/icons-material/ExpandLess";
import ChatBubbleOutlinedIcon from "@mui/icons-material/ChatBubbleOutlined";
import ExpandMoreIcon from "@mui/icons-material/ExpandMore";
import type { CardDto } from "../../types";
import { sortCards, type CardSort } from "../../cardSort";
import { cardRef } from "../../labels";
import CardMenuButton from "../CardMenuButton";
import CardTypeChip from "../CardTypeChip";
import { cardMenuData } from "../useCardFlagMenu";
import CardMarkers from "../CardMarkers";
import ChecklistBadge from "../ChecklistBadge";
import DropSlot from "../DropSlot";
import { dragSource } from "../../pointerDrag";
import Expandable from "../Expandable";
import PriorityIcon from "../PriorityIcon";
import UserAvatar from "../UserAvatar";

/** Callbacks shared by every planning bucket (backlog, sprint, epic). */
export interface BucketProps {
  canEdit: boolean;
  dragged: CardDto | null;
  setDragged: (c: CardDto | null) => void;
  onDrop: () => void;
  onCardClick: (c: CardDto) => void;
  onCardContextMenu?: (e: React.MouseEvent, c: CardDto) => void;
  hideCompleted?: boolean;
  /** Display-only ordering. Anything but "default" suspends drag-to-reorder inside the
   * bucket, since a manual rank can't be seen through a sorted view. */
  sort?: CardSort;
  /** The card being dragged may not go here (a container that cannot hold its type): the bucket
   * dims and takes no drop, rather than accepting one the server would refuse. */
  refusesDrop?: boolean;
}

export interface BucketShellProps extends BucketProps {
  /** Header title - a string, or a custom node (e.g. the epic chip + title + edit button). */
  title: ReactNode;
  /** The bucket's name as plain text: what a screen reader announces on entering it, since the
   * title can be a node with buttons in it. */
  label: string;
  subtitle?: ReactNode;
  headerAction?: ReactNode;
  cards: CardDto[];
  footer?: ReactNode;
  /** Caps the bucket's height; the card list scrolls inside the bordered Paper while the
   * header and footer stay pinned, so scrolled content never clips against the page background. */
  maxHeight?: string | Record<string, string>;
  /** Drop landed on a specific card. Return true when handled (e.g. a reorder) to stop the
   * drop from also triggering the bucket-level onDrop; return false to let it bubble. */
  onDropOnCard?: (target: CardDto) => boolean;
  /** Show a collapse toggle in the header; the bucket still accepts drops when collapsed. */
  collapsible?: boolean;
  /** Controlled collapse: when provided (with onToggleCollapse) the parent owns the state,
   * enabling page-level expand/collapse-all. Omit both for the internal-state fallback. */
  collapsed?: boolean;
  onToggleCollapse?: () => void;
  /** Omit the in-card title row (the column renders its own header instead). */
  hideTitle?: boolean;
  /** Row preset: "default" shows priority/epic-chip/comment-count; "epic" drops those (the
   * bucket IS the epic) and adds a Done chip on completed rows. */
  rowVariant?: "default" | "epic";
  /** Hide the footer while collapsed (e.g. the epic add-task field). */
  hideFooterWhenCollapsed?: boolean;
  /**
   * What the empty state calls the cards ("Drop items here" / "Drop tasks here"). A kind
   * rather than a noun, so each phrase is whole in the catalog instead of English spliced in.
   */
  emptyKind?: "items" | "tasks";
  /** How to open a container's row to what sits in it: its direct children, and the work under
   * it at any depth for its count. Unset: container rows are plain rows. */
  nested?: {
    childrenOf: (id: number) => CardDto[];
    workOf: (id: number) => CardDto[];
  };
}

/**
 * The shared planning bucket: a drop target with drag-reorder slots, optional header
 * (title/subtitle/actions/collapse), the standard card rows, and a footer. Backlog, sprint,
 * and epic buckets are thin wrappers over this so the drag/reorder machinery exists once.
 */
export default function BucketShell({
  title, label, subtitle, headerAction, cards, canEdit, dragged, setDragged, onDrop, onCardClick,
  footer, maxHeight, onDropOnCard, onCardContextMenu, hideCompleted, collapsible,
  collapsed: collapsedProp, onToggleCollapse, hideTitle, sort = "default",
  rowVariant = "default", hideFooterWhenCollapsed, emptyKind = "items", refusesDrop = false, nested,
}: BucketShellProps) {
  const [over, setOver] = useState(false);
  const { t } = useTranslation();
  const [internalCollapsed, setInternalCollapsed] = useState(false);
  const collapsed = collapsedProp ?? internalCollapsed;
  const toggleCollapse = onToggleCollapse ?? (() => setInternalCollapsed((v) => !v));
  // Insertion slot: card id to land before, or "end". Only meaningful for reorders within
  // this bucket - cross-bucket drops keep their rank, so previewing a position would lie.
  const [slot, setSlot] = useState<number | "end" | null>(null);
  const filtered = hideCompleted ? cards.filter((c) => !c.completedAt) : cards;
  const shown = sortCards(filtered, sort);
  // Reordering writes a manual rank the user can't see while a sort is applied, so the drop
  // slots are suspended - cross-bucket drags (assigning to a sprint/epic) still work.
  const isReorder =
    canEdit && sort === "default" && onDropOnCard != null && dragged != null &&
    shown.some((c) => c.id === dragged.id);
  const navigate = useNavigate();
  const epicRow = rowVariant === "epic";
  // A container's row opens to what sits in it, each row at its depth, when `nested` says how.
  // Rows inside are dragged like any other, but take no part in reordering this bucket.
  const [openRows, setOpenRows] = useState<Set<number>>(new Set());
  const toggleRow = (id: number) =>
    setOpenRows((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  const inside = (c: CardDto, depth: number): ReactNode => {
    if (!nested || !c.canContainChildren || !openRows.has(c.id)) return null;
    const children = sortCards(nested.childrenOf(c.id).filter((k) => !hideCompleted || !k.completedAt), sort);
    return children.map((k) => (
      <Fragment key={k.id}>
        {row(k, depth)}
        {inside(k, depth + 1)}
      </Fragment>
    ));
  };
  const row = (c: CardDto, depth: number) => (
    <Paper
      {...(depth === 0 ? { "data-card-id": c.id } : { "data-nested-card-id": c.id })}
      {...dragSource(canEdit, { onStart: () => setDragged(c), onEnd: () => setDragged(null) })}
      onClick={() => onCardClick(c)}
      onContextMenu={(e) => onCardContextMenu?.(e, c)}
      {...cardMenuData(c)}
      sx={{
        p: 1,
        ml: depth * 2.5,
        display: "flex",
        alignItems: "center",
        gap: 1,
        flexWrap: "wrap",
        cursor: "pointer",
        opacity: dragged?.id === c.id ? 0.4 : 1,
        // Match the board's marker styling: flagged -> amber, blocked -> red left stripe.
        bgcolor: c.isFlagged ? "board.flagged" : undefined,
        borderLeft: (theme) => (c.isBlocked ? `3px solid ${theme.palette.error.main}` : undefined),
        "&:hover": { boxShadow: 2 },
      }}
    >
      {/* Only a row with something inside it has the arrow. One with nothing inside has none,
          rather than a hidden arrow keeping its place, which pushed its type chip out of line
          with the work rows beside it. */}
      {nested && c.canContainChildren && nested.childrenOf(c.id).length > 0 && (
        <IconButton
          size="small"
          sx={{ p: 0 }}
          onClick={(e) => {
            e.stopPropagation();
            toggleRow(c.id);
          }}
          aria-label={openRows.has(c.id) ? t("planning.bucket.hideInside", { title: c.title }) : t("planning.bucket.showInside", { title: c.title })}
        >
          {openRows.has(c.id) ? <ExpandLessIcon fontSize="small" /> : <ExpandMoreIcon fontSize="small" />}
        </IconButton>
      )}
      {!epicRow && <PriorityIcon value={c.priority} />}
      <CardTypeChip card={c} />
      <Typography variant="caption" sx={{
        color: "text.secondary"
      }}>
        {cardRef(c)}
      </Typography>
      <CardMarkers card={c} />
      <ChecklistBadge card={c} />
      <Typography
        variant="body2"
        sx={{
          fontWeight: 500,
          flexGrow: 1,
          minWidth: epicRow ? 120 : 200,
          overflowWrap: "anywhere",
          ...(c.completedAt ? { textDecoration: "line-through", color: "text.secondary" } : {})
        }}>
        {c.title}
      </Typography>
      {(c.tags ?? []).slice(0, 3).map((tag) => (
        <Chip key={tag} size="small" variant="outlined" label={tag} sx={{ height: 18, fontSize: 11 }} />
      ))}
      {(c.tags ?? []).length > 3 && (
        <Typography variant="caption" sx={{
          color: "text.secondary"
        }}>
          +{(c.tags ?? []).length - 3}
        </Typography>
      )}
      {!epicRow && c.epicTitle && (
        <Chip
          size="small"
          variant="outlined"
          label={c.epicTitle}
          sx={{ maxWidth: 180, borderColor: c.epicColor ?? undefined, color: c.epicColor ?? undefined }}
          clickable
          onClick={(e) => {
            e.stopPropagation();
            navigate(`/projects/${c.projectId}/containers/${c.epicId}`);
          }}
        />
      )}
      {epicRow && c.completedAt && <Chip size="small" color="success" variant="outlined" label={t("planning.bucket.done")} />}
      {!epicRow && c.commentCount > 0 && (
        <Typography variant="caption" sx={{
          color: "text.secondary"
        }}>
          <ChatBubbleOutlinedIcon sx={{ fontSize: "inherit", verticalAlign: "-0.15em", mr: 0.25 }} />
            {c.commentCount}
        </Typography>
      )}
      {nested && c.canContainChildren && (() => {
        const work = nested.workOf(c.id);
        return (
          <Chip
            size="small"
            variant="outlined"
            label={t("planning.bucket.workDone", { done: work.filter((w) => w.completedAt != null).length, total: work.length })}
          />
        );
      })()}
      {c.storyPoints != null && <Chip size="small" variant="outlined" label={t("planning.bucket.points", { count: c.storyPoints })} />}
      {c.assignedUserName && (
        <UserAvatar name={c.assignedUserName} imageUrl={c.assignedUserImageUrl} size={24} />
      )}
      {/* Phone only. The negative margin lets its 44px target overlap the row's padding rather
          than make the row taller. */}
      <CardMenuButton card={c} onOpen={canEdit ? onCardContextMenu : undefined} sx={{ ml: "auto", my: -1 }} />
    </Paper>
  );

  return (
    <Paper
      variant="outlined"
      role="group"
      aria-label={label}
      onDragOver={(e) => {
        // Not preventing the default is what tells the browser this is no place to drop.
        if (refusesDrop) return;
        e.preventDefault();
        setOver(true);
      }}
      onDragLeave={(e) => {
        // dragleave fires when crossing into children too - only clear on real exits,
        // otherwise the open gap flickers shut while moving inside the bucket.
        if (!e.currentTarget.contains(e.relatedTarget as Node | null)) {
          setOver(false);
          setSlot(null);
        }
      }}
      onDrop={() => {
        const landing = slot;
        setOver(false);
        setSlot(null);
        if (isReorder) {
          // The drop always lands where the gap was shown - regardless of which element
          // the cursor was physically over.
          if (landing === "end") {
            onDrop();
            return;
          }
          const target = landing != null ? cards.find((c) => c.id === landing) : undefined;
          if (target) {
            onDropOnCard?.(target);
            return;
          }
          setDragged(null); // no gap shown (e.g. over the card's own spot) -> no-op
          return;
        }
        onDrop();
      }}
      sx={{
        p: 1.5,
        bgcolor: over ? "board.highlight" : "board.bucket",
        border: (theme) => (over ? `2px solid ${theme.palette.primary.main}` : undefined),
        opacity: refusesDrop ? 0.45 : 1,
        display: "flex",
        flexDirection: "column",
        minHeight: 0,
        maxHeight,
      }}
    >
      {!hideTitle && (
        <Stack
          direction="row"
          sx={{
            justifyContent: "space-between",
            alignItems: "flex-start",
            flexWrap: "wrap",
            gap: 1,
            mb: 1,
            flexShrink: 0
          }}>
          <Stack
            direction="row"
            spacing={0.5}
            sx={{
              alignItems: "flex-start",
              minWidth: 0,
              flexGrow: 1
            }}>
            {collapsible && (
              <IconButton
                size="small"
                sx={{ ml: -0.75, mt: -0.5 }}
                onClick={toggleCollapse}
                aria-label={collapsed ? t("planning.bucket.expand") : t("planning.bucket.collapse")}
              >
                {collapsed ? <ExpandMoreIcon fontSize="small" /> : <ExpandLessIcon fontSize="small" />}
              </IconButton>
            )}
            <Box sx={{ minWidth: 0, flexGrow: 1 }}>
              {typeof title === "string" ? <Typography sx={{
                fontWeight: 600
              }}>{title}</Typography> : title}
              {subtitle}
            </Box>
          </Stack>
          {headerAction}
        </Stack>
      )}

      <Expandable open={!collapsed}>
        <Box
          onDragOver={(e) => {
            if (!isReorder) return; // cross-bucket drags keep the plain bucket highlight
            e.preventDefault();
            e.stopPropagation();
            setOver(true);
            // Resolve the insertion point from the cursor position against card midpoints,
            // so hovering gaps or background never bounces the slot around.
            const els = Array.from(e.currentTarget.querySelectorAll<HTMLElement>("[data-card-id]"));
            let next: number | "end" = "end";
            for (const el of els) {
              const r = el.getBoundingClientRect();
              if (e.clientY < r.top + r.height / 2) {
                next = Number(el.dataset.cardId);
                break;
              }
            }
            setSlot(next === dragged?.id ? null : next);
          }}
          // No negative right margin here: Expandable clips this box, so bleeding past its
          // edge to reclaim the gutter would shave the outer edge off the scrollbar.
          sx={{ overflowY: "auto", minHeight: 0, pr: 0.5 }}
        >
          <Stack spacing={0.75}>
            {shown.map((c) => (
              <Fragment key={c.id}>
              {isReorder && slot === c.id && (
                <DropSlot
                  onDropHere={() => {
                    setSlot(null);
                    setOver(false);
                    onDropOnCard?.(c);
                  }}
                />
              )}
              {row(c, 0)}
              {inside(c, 1)}
              </Fragment>
            ))}
            {isReorder && slot === "end" && (
              <DropSlot
                onDropHere={() => {
                  setSlot(null);
                  setOver(false);
                  onDrop();
                }}
              />
            )}
          </Stack>
  
          {shown.length === 0 && (
            <Typography
              variant="caption"
              sx={{
                color: "text.secondary",
                display: "block",
                px: 0.5,
                py: 1.5
              }}>
              {hideCompleted && cards.length > 0
                ? emptyKind === "tasks" ? t("planning.bucket.allDoneTasks") : t("planning.bucket.allDoneItems")
                : emptyKind === "tasks" ? t("planning.bucket.dropTasks") : t("planning.bucket.dropItems")}
            </Typography>
          )}
        </Box>
      </Expandable>

      {footer && (!collapsed || !hideFooterWhenCollapsed) && <Box sx={{ flexShrink: 0 }}>{footer}</Box>}
    </Paper>
  );
}
