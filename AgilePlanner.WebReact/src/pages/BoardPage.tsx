import { Fragment, useEffect, useMemo, useState } from "react";
import { Link as RouterLink, useNavigate, useParams } from "react-router-dom";
import {
  Alert,
  Box,

  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  IconButton,

  ListItemIcon,
  Menu,
  MenuItem,
  Paper,
  Stack,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Tooltip,
  Typography,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import BlockIcon from "@mui/icons-material/Block";
import FlagIcon from "@mui/icons-material/Flag";
import LaunchIcon from "@mui/icons-material/Launch";
import CloseIcon from "@mui/icons-material/Close";
import PersonOutlineIcon from "@mui/icons-material/PersonOutline";
import ViewWeekIcon from "@mui/icons-material/ViewWeek";
import {
  useAssignCardUserMutation,
  useCreateCardMutation,
  useFlagCardMutation,
  useCreateColumnMutation,
  useCreateSwimlaneMutation,
  useDeleteColumnMutation,
  useDeleteSwimlaneMutation,
  useGetBoardQuery,
  useGetCardsBySprintQuery,
  useGetBacklogQuery,
  useGetColumnsQuery,
  useGetMembersQuery,
  useGetProjectQuery,
  useGetSprintsQuery,
  useGetSwimlanesQuery,
  useMoveCardMutation,
} from "../store/api";
import { ProjectRole, type BoardColumnDto, type CardDto } from "../types";
import { cardRef, cardTypeColor, cardTypeLabel } from "../labels";
import { projectFeatures } from "../features";
import { canEditProject } from "../permissions";
import CardEditorDialog from "../components/CardEditorDialog";
import DropSlot from "../components/DropSlot";
import UserAvatar from "../components/UserAvatar";

const COL_WIDTH = 280;
/** Every card on the board renders at exactly this height so columns stay visually regular.
 * Sized to fit the header row, two full title lines, and the meta row without clipping. */
const CARD_HEIGHT = 104;

/** A board row: a configured swimlane, or an assignee in "by assignee" mode. */
interface Lane {
  key: string;
  name: string | null;
  laneId: number | null;
  userId: string | null;
  imageUrl?: string | null;
}

export default function BoardPage() {
  const boardId = Number(useParams().boardId);
  const navigate = useNavigate();
  const { data: board } = useGetBoardQuery(boardId);
  const projectId = board?.projectId ?? 0;
  const { data: project } = useGetProjectQuery(projectId, { skip: !projectId });
  const { data: columns = [] } = useGetColumnsQuery(boardId);
  const { data: swimlanes = [] } = useGetSwimlanesQuery(boardId);
  const { data: sprints = [] } = useGetSprintsQuery(projectId, { skip: !projectId });
  const { data: members = [] } = useGetMembersQuery(projectId, { skip: !projectId });

  const activeSprint = sprints.find((s) => s.isActive) ?? null;

  // The board shows the working set: the active sprint's cards, or the backlog when no sprint is
  // active. Cards are fetched by that set (not by board), so items pulled from the backlog show up.
  const { data: sprintCards = [] } = useGetCardsBySprintQuery(activeSprint?.id ?? 0, { skip: !activeSprint });
  const { data: backlogCards = [] } = useGetBacklogQuery(projectId, { skip: !projectId || !!activeSprint });
  const cards = activeSprint ? sprintCards : backlogCards;

  const [createColumn] = useCreateColumnMutation();
  const [deleteColumn] = useDeleteColumnMutation();
  const [createSwimlane] = useCreateSwimlaneMutation();
  const [deleteSwimlane] = useDeleteSwimlaneMutation();
  const [createCard] = useCreateCardMutation();
  const [moveCard] = useMoveCardMutation();
  const [assignCardUser] = useAssignCardUserMutation();
  const [flagCard] = useFlagCardMutation();

  const isAdmin = project?.myRole === ProjectRole.Admin;
  const canEdit = canEditProject(project);
  const features = projectFeatures(project);

  const [dragged, setDragged] = useState<number | null>(null);
  // Where the dragged card would land: opens a gap in that cell (before a card, or at the end).
  const [dropHint, setDropHint] = useState<{ key: string; before: number | null } | null>(null);
  // The cell under the cursor: its whole area highlights so tall cells clearly read as droppable.
  const [hoverCell, setHoverCell] = useState<string | null>(null);
  // Rows are either the configured swimlanes or one lane per assignee; remembered per board.
  const [laneMode, setLaneMode] = useState<"configured" | "assignee">("configured");
  useEffect(() => {
    setLaneMode(localStorage.getItem(`agileplanner.board.lanes.${boardId}`) === "assignee" ? "assignee" : "configured");
  }, [boardId]);
  const changeLaneMode = (_e: unknown, v: "configured" | "assignee" | null) => {
    if (!v) return;
    setLaneMode(v);
    localStorage.setItem(`agileplanner.board.lanes.${boardId}`, v);
  };
  const [selected, setSelected] = useState<CardDto | null>(null);
  // Right-click context menu on a card, and the "mark blocked" reason prompt.
  const [ctxMenu, setCtxMenu] = useState<{ x: number; y: number; card: CardDto } | null>(null);
  const [blocking, setBlocking] = useState<{ card: CardDto; reason: string } | null>(null);
  const [addCell, setAddCell] = useState<string | null>(null);
  const [newTitle, setNewTitle] = useState("");
  const [colDialog, setColDialog] = useState(false);
  const [laneDialog, setLaneDialog] = useState(false);
  const [newName, setNewName] = useState("");
  const [newColState, setNewColState] = useState("");
  const [error, setError] = useState<string | null>(null);

  const laneIds = useMemo(() => new Set(swimlanes.map((s) => s.id)), [swimlanes]);

  const lanes = useMemo<Lane[]>(() => {
    if (laneMode === "assignee") {
      const result: Lane[] = [{ key: "unassigned", name: "Unassigned", laneId: null, userId: null }];
      const known = new Set<string>();
      for (const m of members) {
        known.add(m.userId);
        result.push({ key: m.userId, name: m.displayName, laneId: null, userId: m.userId, imageUrl: m.profileImageUrl });
      }
      // Assignees who are no longer members still get a lane so their cards stay visible.
      for (const c of cards) {
        if (c.assignedUserId && !known.has(c.assignedUserId)) {
          known.add(c.assignedUserId);
          result.push({
            key: c.assignedUserId,
            name: c.assignedUserName ?? "Former member",
            laneId: null,
            userId: c.assignedUserId,
            imageUrl: c.assignedUserImageUrl,
          });
        }
      }
      return result;
    }
    if (swimlanes.length === 0) {
      return [{ key: "general", name: null, laneId: null, userId: null }];
    }
    return [
      { key: "general", name: "General", laneId: null, userId: null },
      ...[...swimlanes]
        .sort((a, b) => a.position - b.position)
        .map((s) => ({ key: `lane-${s.id}`, name: s.name, laneId: s.id, userId: null })),
    ];
  }, [laneMode, members, cards, swimlanes]);

  const orderedColumns = useMemo(() => [...columns].sort((a, b) => a.position - b.position), [columns]);

  // The board places cards by workflow STATE: a card shows in the column whose mapped state
  // matches its state. Cards whose state no column maps to go to the orphan panel instead
  // of being guessed into a column — so board edits can never mislabel work.
  const columnState = (col: BoardColumnDto): string => col.mappedState ?? col.name;
  const cardColumn = (c: CardDto): number | null =>
    orderedColumns.find((col) => columnState(col) === c.state)?.id ?? null;

  const orphans = cards
    .filter((c) => cardColumn(c) === null)
    .sort((a, b) => (a.sortOrder ?? 0) - (b.sortOrder ?? 0));

  const inLane = (c: CardDto, lane: Lane) =>
    laneMode === "assignee"
      ? (c.assignedUserId ?? null) === lane.userId
      : lane.laneId === null
        ? c.swimlaneId == null || !laneIds.has(c.swimlaneId)
        : c.swimlaneId === lane.laneId;

  const cardsInCell = (columnId: number, lane: Lane) =>
    cards
      .filter((c) => cardColumn(c) === columnId)
      .filter((c) => inLane(c, lane))
      .sort((a, b) => (a.sortOrder ?? 0) - (b.sortOrder ?? 0));

  const cellKey = (columnId: number, lane: Lane) => `${columnId}:${lane.key}`;

  // Positional reordering is only allowed within the card's current cell; cross-cell drops
  // keep the card's rank, so this decides whether a drop position is meaningful.
  const isSameCell = (columnId: number, lane: Lane): boolean => {
    const d = cards.find((c) => c.id === dragged);
    return d != null && cardColumn(d) === columnId && inLane(d, lane);
  };

  const run = async (fn: () => Promise<unknown>) => {
    setError(null);
    try {
      await fn();
    } catch (e) {
      setError(e instanceof Error ? e.message : "Something went wrong.");
    }
  };

  const onDropInCell = (columnId: number, lane: Lane, beforeCardId?: number) => {
    setDropHint(null);
    setHoverCell(null);
    if (dragged == null) return;
    const draggedCard = cards.find((c) => c.id === dragged);
    // Kanban projects treat WIP limits as hard: block moves into a full column
    // (moving within the same column is always fine).
    if (features.hardWip) {
      const target = orderedColumns.find((c) => c.id === columnId);
      const alreadyThere = draggedCard != null && cardColumn(draggedCard) === columnId;
      if (target?.wipLimit != null && !alreadyThere) {
        const count = cards.filter((c) => cardColumn(c) === columnId).length;
        if (count >= target.wipLimit) {
          setDragged(null);
          setError(`"${target.name}" is at its WIP limit (${target.wipLimit}). Finish something first.`);
          return;
        }
      }
    }
    // Only same-cell drags reposition; cross-cell drops send a null index so the server
    // slots the card in by its existing sort order.
    let targetIndex: number | null = null;
    if (isSameCell(columnId, lane)) {
      const ordered = cardsInCell(columnId, lane).filter((c) => c.id !== dragged);
      const before = beforeCardId != null ? ordered.findIndex((c) => c.id === beforeCardId) : -1;
      targetIndex = before >= 0 ? before : ordered.length;
    }
    const id = dragged;
    setDragged(null);
    void run(async () => {
      // In assignee mode, changing lanes reassigns the card (narrow endpoint); the card's
      // configured swimlane placement is left untouched.
      if (laneMode === "assignee" && draggedCard && (draggedCard.assignedUserId ?? null) !== lane.userId) {
        await assignCardUser({ id, userId: lane.userId }).unwrap();
      }
      await moveCard({
        id,
        body: {
          columnId,
          swimlaneId: laneMode === "assignee" ? draggedCard?.swimlaneId ?? null : lane.laneId,
          targetIndex,
        },
      }).unwrap();
    });
  };

  const openCardMenu = (e: React.MouseEvent, card: CardDto) => {
    e.preventDefault();
    if (!canEdit) return;
    setCtxMenu({ x: e.clientX, y: e.clientY, card });
  };

  const toggleFlag = () => {
    const c = ctxMenu?.card;
    setCtxMenu(null);
    if (!c) return;
    void run(() => flagCard({ id: c.id, body: { isFlagged: !c.isFlagged } }).unwrap());
  };

  const toggleBlocked = () => {
    const c = ctxMenu?.card;
    setCtxMenu(null);
    if (!c) return;
    if (c.isBlocked) {
      void run(() => flagCard({ id: c.id, body: { isBlocked: false } }).unwrap());
    } else {
      setBlocking({ card: c, reason: "" });
    }
  };

  const confirmBlock = () => {
    const b = blocking;
    setBlocking(null);
    if (!b) return;
    void run(() =>
      flagCard({ id: b.card.id, body: { isBlocked: true, blockedReason: b.reason.trim() || null } }).unwrap(),
    );
  };

  const addCard = (columnId: number, lane: Lane) => {
    if (!newTitle.trim() || !board) return;
    void run(async () => {
      await createCard({
        projectId: board.projectId,
        boardId,
        columnId,
        swimlaneId: laneMode === "configured" ? lane.laneId : null,
        // Adding into an assignee lane creates the card already assigned to that person.
        assignedUserId: laneMode === "assignee" ? lane.userId : null,
        title: newTitle.trim(),
        type: features.defaultCardType,
        // Join the current working set so the new card shows up where it was added.
        sprintId: activeSprint ? activeSprint.id : null,
      }).unwrap();
      setNewTitle("");
      setAddCell(null);
    });
  };

  if (!board) return <Typography color="text.secondary">Loading board…</Typography>;

  return (
    <Box>
      <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1} mb={2}>
        <Box>
          <Typography variant="h5">{board.name}</Typography>
          <Typography variant="body2" color="text.secondary">
            {activeSprint ? `Active sprint: ${activeSprint.name}` : "Backlog (no active sprint)"}
          </Typography>
        </Box>
        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap">
          <ToggleButtonGroup size="small" exclusive value={laneMode} onChange={changeLaneMode} aria-label="Swimlane mode">
            <ToggleButton value="configured" sx={{ px: 1.5, textTransform: "none" }}>
              Swimlanes
            </ToggleButton>
            <ToggleButton value="assignee" sx={{ px: 1.5, textTransform: "none" }}>
              By assignee
            </ToggleButton>
          </ToggleButtonGroup>
          <Button size="small" component={RouterLink} to={`/projects/${board.projectId}`}>
            Backlog &amp; sprints
          </Button>
          {isAdmin && (
            <>
              <Button size="small" variant="outlined" startIcon={<AddIcon />} onClick={() => setColDialog(true)}>
                Column
              </Button>
              <Button size="small" variant="outlined" startIcon={<AddIcon />} onClick={() => setLaneDialog(true)}>
                Swimlane
              </Button>
            </>
          )}
        </Stack>
      </Stack>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {orderedColumns.length === 0 ? (
        <Typography color="text.secondary">
          This board has no columns yet. {isAdmin ? "Add one to get started." : "An admin needs to add columns."}
        </Typography>
      ) : (
        <Stack direction="row" spacing={2} alignItems="flex-start">
        {/* The board is its own scroll container (capped to the viewport) so the column
            headers can stick to its top while scrolling down. */}
        <Box sx={{ overflow: "auto", pb: 2, flexGrow: 1, minWidth: 0, maxHeight: { md: "calc(100vh - 180px)" } }}>
          <Box sx={{ display: "inline-block", minWidth: "100%" }}>
            {/* Column headers: sticky vertically, but scroll horizontally with the columns. */}
            <Stack
              direction="row"
              spacing={2}
              sx={{ mb: 1, position: "sticky", top: 0, zIndex: 2, bgcolor: "background.default" }}
            >
              {orderedColumns.map((col) => {
                const count = cards.filter((c) => cardColumn(c) === col.id).length;
                const over = col.wipLimit != null && count > col.wipLimit;
                return (
                  <Stack
                    key={col.id}
                    direction="row"
                    justifyContent="space-between"
                    alignItems="center"
                    sx={{ width: COL_WIDTH, flexShrink: 0, px: 1, py: 0.5, borderBottom: 2, borderColor: "divider" }}
                  >
                    <Box sx={{ minWidth: 0 }}>
                      <Typography fontWeight={600} noWrap>
                        {col.name}
                      </Typography>
                      {columnState(col) !== col.name && (
                        <Typography variant="caption" color="text.secondary" noWrap display="block">
                          State: {columnState(col)}
                        </Typography>
                      )}
                    </Box>
                    <Stack direction="row" alignItems="center" spacing={0.5}>
                      <Chip
                        size="small"
                        color={over ? "error" : "default"}
                        label={col.wipLimit != null ? `${count} / ${col.wipLimit}` : count}
                      />
                      {isAdmin && (
                        <IconButton size="small" onClick={() => run(() => deleteColumn(col.id).unwrap())}>
                          <CloseIcon fontSize="inherit" />
                        </IconButton>
                      )}
                    </Stack>
                  </Stack>
                );
              })}
            </Stack>

            {/* Lane rows: configured swimlanes, or one row per assignee */}
            {lanes.map((lane) => (
              <Box key={lane.key}>
                {lane.name && (
                  <Stack
                    direction="row"
                    alignItems="center"
                    spacing={1}
                    sx={{ mt: 1, py: 0.5, borderTop: 1, borderColor: "divider" }}
                  >
                    {laneMode === "assignee" ? (
                      lane.userId ? (
                        <UserAvatar name={lane.name} imageUrl={lane.imageUrl} size={22} tooltip={false} />
                      ) : (
                        <PersonOutlineIcon fontSize="small" color="action" />
                      )
                    ) : (
                      <ViewWeekIcon fontSize="small" color="action" />
                    )}
                    <Typography fontWeight={600} color="text.secondary">
                      {lane.name}
                    </Typography>
                    {laneMode === "configured" && isAdmin && lane.laneId != null && (
                      <IconButton size="small" onClick={() => run(() => deleteSwimlane(lane.laneId!).unwrap())}>
                        <CloseIcon fontSize="inherit" />
                      </IconButton>
                    )}
                  </Stack>
                )}
                {/* Cells stretch to the tallest column in the row so every column is an
                    equally tall drop target, not just the fullest one. */}
                <Stack direction="row" spacing={2} alignItems="stretch">
                  {orderedColumns.map((col) => {
                    const cells = cardsInCell(col.id, lane);
                    const key = cellKey(col.id, lane);
                    return (
                      <Paper
                        key={col.id}
                        variant="outlined"
                        onDragOver={(e) => {
                          e.preventDefault();
                          if (dragged == null) return;
                          if (hoverCell !== key) setHoverCell(key);
                          // The insertion gap only shows for same-cell reorders — cross-cell
                          // drops keep the card's rank, so a positional preview would lie.
                          if (!isSameCell(col.id, lane)) {
                            if (dropHint != null) setDropHint(null);
                            return;
                          }
                          // Resolve the insertion point from the cursor position against card
                          // midpoints — gaps, margins, and cell background all resolve to a
                          // stable slot instead of bouncing it around.
                          const els = Array.from(e.currentTarget.querySelectorAll<HTMLElement>("[data-card-id]"));
                          let before: number | "end" = "end";
                          for (const el of els) {
                            const r = el.getBoundingClientRect();
                            if (e.clientY < r.top + r.height / 2) {
                              before = Number(el.dataset.cardId);
                              break;
                            }
                          }
                          if (before === dragged) {
                            if (dropHint != null) setDropHint(null);
                            return;
                          }
                          const b = before === "end" ? null : before;
                          if (dropHint?.key !== key || dropHint.before !== b) {
                            setDropHint({ key, before: b });
                          }
                        }}
                        onDragLeave={(e) => {
                          if (!e.currentTarget.contains(e.relatedTarget as Node | null)) {
                            if (dropHint?.key === key) setDropHint(null);
                            if (hoverCell === key) setHoverCell(null);
                          }
                        }}
                        onDrop={() => {
                          if (!isSameCell(col.id, lane)) {
                            // Cross-cell: move the card, keeping its current sort order.
                            onDropInCell(col.id, lane);
                          } else if (dropHint?.key === key) {
                            // Same-cell reorder lands where the gap was shown.
                            onDropInCell(col.id, lane, dropHint.before ?? undefined);
                          } else {
                            // Same cell, no position indicated → nothing to do.
                            setDragged(null);
                            setDropHint(null);
                            setHoverCell(null);
                          }
                        }}
                        sx={{
                          width: COL_WIDTH,
                          flexShrink: 0,
                          p: 1,
                          mb: 1.5,
                          bgcolor: hoverCell === key ? "#e7f1ff" : "grey.100",
                          // Outline (not border) so the highlight doesn't shift the layout.
                          outline: hoverCell === key ? "2px solid #1b6ec2" : "none",
                          outlineOffset: "-2px",
                          // Room for at least one full card (or its drop slot) even when empty.
                          minHeight: CARD_HEIGHT + 16,
                        }}
                      >
                        {cells.map((card) => (
                          <Fragment key={card.id}>
                          {dragged != null && dropHint?.key === key && dropHint.before === card.id && (
                            <DropSlot height={CARD_HEIGHT} onDropHere={() => onDropInCell(col.id, lane, card.id)} />
                          )}
                          <Paper
                            data-card-id={card.id}
                            draggable={canEdit}
                            onDragStart={() => setDragged(card.id)}
                            onDragEnd={() => {
                              setDragged(null);
                              setDropHint(null);
                              setHoverCell(null);
                            }}
                            onClick={() => setSelected(card)}
                            onContextMenu={(e) => openCardMenu(e, card)}
                            sx={{
                              px: 1,
                              py: 0.75,
                              mb: 0.75,
                              height: CARD_HEIGHT,
                              cursor: "pointer",
                              display: "flex",
                              flexDirection: "column",
                              overflow: "hidden",
                              opacity: dragged === card.id ? 0.4 : 1,
                              bgcolor: card.isFlagged ? "#fff8e1" : undefined,
                              borderLeft: card.isBlocked ? "3px solid #d32f2f" : undefined,
                              "&:hover": { boxShadow: 3 },
                            }}
                          >
                            {/* Fixed-size card: three stable rows; overflowing content is
                                clipped/ellipsized so every card has the same footprint. */}
                            <Stack direction="row" alignItems="center" spacing={0.5} sx={{ flexShrink: 0 }}>
                              <Chip size="small" color={cardTypeColor(card.type)} label={cardTypeLabel(card.type)} />
                              <Typography variant="caption" color="text.secondary" sx={{ whiteSpace: "nowrap" }}>
                                {cardRef(card)}
                              </Typography>
                              {card.isFlagged && (
                                <Tooltip title="Flagged">
                                  <FlagIcon color="warning" sx={{ fontSize: 16 }} />
                                </Tooltip>
                              )}
                              {card.isBlocked && (
                                <Tooltip title={card.blockedReason ? `Blocked: ${card.blockedReason}` : "Blocked"}>
                                  <BlockIcon color="error" sx={{ fontSize: 16 }} />
                                </Tooltip>
                              )}
                              <Box sx={{ flexGrow: 1 }} />
                              {card.assignedUserName && (
                                <UserAvatar name={card.assignedUserName} imageUrl={card.assignedUserImageUrl} size={22} />
                              )}
                            </Stack>
                            <Typography
                              variant="body2"
                              fontWeight={500}
                              sx={{
                                mt: 0.5,
                                flexGrow: 1,
                                lineHeight: 1.3,
                                overflow: "hidden",
                                display: "-webkit-box",
                                WebkitLineClamp: 2,
                                WebkitBoxOrient: "vertical",
                                overflowWrap: "anywhere",
                              }}
                            >
                              {card.title}
                            </Typography>
                            <Stack direction="row" alignItems="center" spacing={0.5} sx={{ flexShrink: 0, overflow: "hidden", minHeight: 24 }}>
                              {card.epicTitle && (
                                <Chip
                                  size="small"
                                  variant="outlined"
                                  color={card.epicColor ? undefined : "primary"}
                                  label={card.epicTitle}
                                  sx={{
                                    maxWidth: 120,
                                    ...(card.epicColor ? { borderColor: card.epicColor, color: card.epicColor } : {}),
                                  }}
                                  clickable
                                  onClick={(e) => {
                                    e.stopPropagation();
                                    navigate(`/projects/${card.projectId}/epics`);
                                  }}
                                />
                              )}
                              {card.storyPoints != null && (
                                <Chip size="small" variant="outlined" label={`${card.storyPoints}`} title="Story points" />
                              )}
                              {card.commentCount > 0 && (
                                <Typography variant="caption" color="text.secondary" sx={{ whiteSpace: "nowrap" }}>
                                  💬{card.commentCount}
                                </Typography>
                              )}
                            </Stack>
                          </Paper>
                          </Fragment>
                        ))}

                        {dragged != null && dropHint?.key === key && dropHint.before === null && (
                          <DropSlot height={CARD_HEIGHT} onDropHere={() => onDropInCell(col.id, lane)} />
                        )}

                        {addCell === key ? (
                          <Box>
                            <TextField
                              size="small"
                              fullWidth
                              multiline
                              autoFocus
                              placeholder="What needs to be done?"
                              value={newTitle}
                              onChange={(e) => setNewTitle(e.target.value)}
                              onKeyDown={(e) => {
                                if (e.key === "Enter" && !e.shiftKey) {
                                  e.preventDefault();
                                  addCard(col.id, lane);
                                }
                              }}
                            />
                            <Stack direction="row" spacing={1} mt={0.5}>
                              <Button size="small" variant="contained" onClick={() => addCard(col.id, lane)}>
                                Add
                              </Button>
                              <Button size="small" onClick={() => setAddCell(null)}>
                                Cancel
                              </Button>
                            </Stack>
                          </Box>
                        ) : canEdit ? (
                          <Button
                            size="small"
                            fullWidth
                            startIcon={<AddIcon />}
                            sx={{ justifyContent: "flex-start" }}
                            onClick={() => {
                              setAddCell(key);
                              setNewTitle("");
                            }}
                          >
                            Add a card
                          </Button>
                        ) : null}
                      </Paper>
                    );
                  })}
                </Stack>
              </Box>
            ))}
          </Box>
        </Box>

        {/* Orphans: cards whose state no column maps to (state deleted, column removed,
            workflow changed mid-sprint). Drag one into a column to put it back in play. */}
        {orphans.length > 0 && (
          <Paper
            variant="outlined"
            sx={{
              width: 260,
              flexShrink: 0,
              p: 1.5,
              bgcolor: "grey.50",
              maxHeight: { md: "calc(100vh - 180px)" },
              overflowY: "auto",
            }}
          >
            <Typography fontWeight={600}>Off-board tasks</Typography>
            <Typography variant="caption" color="text.secondary" display="block" mb={1}>
              These tasks are in a state no column shows. Drag one into a column to bring it back.
            </Typography>
            <Stack spacing={0.75}>
              {orphans.map((card) => (
                <Paper
                  key={card.id}
                  draggable={canEdit}
                  onDragStart={() => setDragged(card.id)}
                  onDragEnd={() => setDragged(null)}
                  onClick={() => setSelected(card)}
                  onContextMenu={(e) => openCardMenu(e, card)}
                  sx={{
                    p: 1,
                    cursor: "pointer",
                    opacity: dragged === card.id ? 0.4 : 1,
                    "&:hover": { boxShadow: 2 },
                  }}
                >
                  <Stack direction="row" spacing={0.5} alignItems="center" flexWrap="wrap" useFlexGap>
                    <Chip size="small" color={cardTypeColor(card.type)} label={cardTypeLabel(card.type)} />
                    <Chip size="small" variant="outlined" color="warning" label={card.state} />
                  </Stack>
                  <Typography variant="body2" fontWeight={500} sx={{ mt: 0.5, overflowWrap: "anywhere" }}>
                    {card.title}
                  </Typography>
                  <Typography variant="caption" color="text.secondary">
                    {cardRef(card)}
                  </Typography>
                </Paper>
              ))}
            </Stack>
          </Paper>
        )}
        </Stack>
      )}

      <CardEditorDialog
        card={selected}
        members={members}
        sprints={sprints}
        onClose={() => setSelected(null)}
        readOnly={!canEdit}
      />

      {/* Card context menu (right-click) */}
      <Menu
        open={ctxMenu != null}
        onClose={() => setCtxMenu(null)}
        anchorReference="anchorPosition"
        anchorPosition={ctxMenu ? { top: ctxMenu.y, left: ctxMenu.x } : undefined}
      >
        <MenuItem
          onClick={() => {
            const c = ctxMenu?.card;
            setCtxMenu(null);
            if (c) setSelected(c);
          }}
        >
          <ListItemIcon>
            <LaunchIcon fontSize="small" />
          </ListItemIcon>
          Open
        </MenuItem>
        <MenuItem onClick={toggleFlag}>
          <ListItemIcon>
            <FlagIcon fontSize="small" color="warning" />
          </ListItemIcon>
          {ctxMenu?.card.isFlagged ? "Remove flag" : "Add flag"}
        </MenuItem>
        <MenuItem onClick={toggleBlocked}>
          <ListItemIcon>
            <BlockIcon fontSize="small" color="error" />
          </ListItemIcon>
          {ctxMenu?.card.isBlocked ? "Mark as unblocked" : "Mark as blocked…"}
        </MenuItem>
      </Menu>

      {/* Blocked-reason prompt */}
      {blocking && (
        <Dialog open onClose={() => setBlocking(null)} fullWidth maxWidth="xs">
          <DialogTitle>Mark "{blocking.card.title}" as blocked</DialogTitle>
          <DialogContent>
            <TextField
              autoFocus
              fullWidth
              multiline
              label="Reason (optional)"
              placeholder="What is it waiting on?"
              value={blocking.reason}
              onChange={(e) => setBlocking({ ...blocking, reason: e.target.value })}
              sx={{ mt: 1 }}
            />
          </DialogContent>
          <DialogActions>
            <Button onClick={() => setBlocking(null)}>Cancel</Button>
            <Button variant="contained" color="error" startIcon={<BlockIcon />} onClick={confirmBlock}>
              Mark blocked
            </Button>
          </DialogActions>
        </Dialog>
      )}

      {/* Add column dialog */}
      <Dialog open={colDialog} onClose={() => setColDialog(false)} fullWidth maxWidth="xs">
        <DialogTitle>Add column</DialogTitle>
        <DialogContent>
          <TextField
            autoFocus
            fullWidth
            label="Column name"
            value={newName}
            onChange={(e) => setNewName(e.target.value)}
            sx={{ mt: 1 }}
          />
          <TextField
            fullWidth
            label="Workflow state"
            value={newColState}
            onChange={(e) => setNewColState(e.target.value)}
            placeholder={newName.trim() || "Defaults to the column name"}
            helperText={`Which state this column shows. Tasks dragged here enter that state; "Closed" means complete.`}
            sx={{ mt: 2 }}
          />
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setColDialog(false)}>Cancel</Button>
          <Button
            variant="contained"
            disabled={!newName.trim()}
            onClick={() =>
              run(async () => {
                await createColumn({
                  boardId,
                  name: newName.trim(),
                  position: columns.length === 0 ? 0 : Math.max(...columns.map((c) => c.position)) + 1,
                  mappedState: newColState.trim() || null,
                }).unwrap();
                setNewName("");
                setNewColState("");
                setColDialog(false);
              })
            }
          >
            Add
          </Button>
        </DialogActions>
      </Dialog>

      {/* Add swimlane dialog */}
      <Dialog open={laneDialog} onClose={() => setLaneDialog(false)} fullWidth maxWidth="xs">
        <DialogTitle>Add swimlane</DialogTitle>
        <DialogContent>
          <TextField
            autoFocus
            fullWidth
            label="Swimlane name"
            value={newName}
            onChange={(e) => setNewName(e.target.value)}
            sx={{ mt: 1 }}
          />
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setLaneDialog(false)}>Cancel</Button>
          <Button
            variant="contained"
            disabled={!newName.trim()}
            onClick={() =>
              run(async () => {
                await createSwimlane({
                  boardId,
                  name: newName.trim(),
                  position: swimlanes.length === 0 ? 0 : Math.max(...swimlanes.map((s) => s.position)) + 1,
                }).unwrap();
                setNewName("");
                setLaneDialog(false);
              })
            }
          >
            Add
          </Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}
