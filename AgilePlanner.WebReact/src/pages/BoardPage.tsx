import { useMemo, useState } from "react";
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

  Paper,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import CloseIcon from "@mui/icons-material/Close";
import ViewWeekIcon from "@mui/icons-material/ViewWeek";
import {
  useCreateCardMutation,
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
import { ProjectRole, ProjectType, type CardDto } from "../types";
import { cardRef, cardTypeColor, cardTypeLabel } from "../labels";
import { projectFeatures } from "../features";
import CardEditorDialog from "../components/CardEditorDialog";
import UserAvatar from "../components/UserAvatar";

const COL_WIDTH = 280;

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

  const isAdmin = project?.myRole === ProjectRole.Admin;
  const canEdit = project != null && project.myRole !== ProjectRole.Observer;
  const features = projectFeatures(project?.type ?? ProjectType.Generic);

  const [dragged, setDragged] = useState<number | null>(null);
  const [selected, setSelected] = useState<CardDto | null>(null);
  const [addCell, setAddCell] = useState<string | null>(null);
  const [newTitle, setNewTitle] = useState("");
  const [colDialog, setColDialog] = useState(false);
  const [laneDialog, setLaneDialog] = useState(false);
  const [newName, setNewName] = useState("");
  const [error, setError] = useState<string | null>(null);

  const laneIds = useMemo(() => new Set(swimlanes.map((s) => s.id)), [swimlanes]);

  const rows: { id: number | null; name: string | null }[] =
    swimlanes.length === 0
      ? [{ id: null, name: null }]
      : [{ id: null, name: "General" }, ...[...swimlanes].sort((a, b) => a.position - b.position)];

  const orderedColumns = useMemo(() => [...columns].sort((a, b) => a.position - b.position), [columns]);
  const firstColumnId = orderedColumns[0]?.id ?? null;

  // A card with no column is shown in the first column (e.g. items just pulled from the backlog),
  // so nothing in the working set is invisible. Dragging it then persists a real columnId.
  const effectiveColumn = (c: CardDto): number | null => c.columnId ?? firstColumnId;

  const cardsInCell = (columnId: number, laneId: number | null) =>
    cards
      .filter((c) => effectiveColumn(c) === columnId)
      .filter((c) =>
        laneId === null ? c.swimlaneId == null || !laneIds.has(c.swimlaneId) : c.swimlaneId === laneId,
      )
      .sort((a, b) => (a.sortOrder ?? 0) - (b.sortOrder ?? 0));

  const cellKey = (columnId: number, laneId: number | null) => `${columnId}:${laneId ?? "_"}`;

  const run = async (fn: () => Promise<unknown>) => {
    setError(null);
    try {
      await fn();
    } catch (e) {
      setError(e instanceof Error ? e.message : "Something went wrong.");
    }
  };

  const onDropInCell = (columnId: number, laneId: number | null, beforeCardId?: number) => {
    if (dragged == null) return;
    // Kanban projects treat WIP limits as hard: block moves into a full column
    // (moving within the same column is always fine).
    if (features.hardWip) {
      const target = orderedColumns.find((c) => c.id === columnId);
      const draggedCard = cards.find((c) => c.id === dragged);
      const alreadyThere = draggedCard != null && effectiveColumn(draggedCard) === columnId;
      if (target?.wipLimit != null && !alreadyThere) {
        const count = cards.filter((c) => effectiveColumn(c) === columnId).length;
        if (count >= target.wipLimit) {
          setDragged(null);
          setError(`"${target.name}" is at its WIP limit (${target.wipLimit}). Finish something first.`);
          return;
        }
      }
    }
    const ordered = cardsInCell(columnId, laneId).filter((c) => c.id !== dragged);
    const index = beforeCardId != null ? ordered.findIndex((c) => c.id === beforeCardId) : ordered.length;
    const id = dragged;
    setDragged(null);
    void run(() =>
      moveCard({ id, body: { columnId, swimlaneId: laneId, targetIndex: index < 0 ? ordered.length : index } }).unwrap(),
    );
  };

  const addCard = (columnId: number, laneId: number | null) => {
    if (!newTitle.trim() || !board) return;
    void run(async () => {
      await createCard({
        projectId: board.projectId,
        boardId,
        columnId,
        swimlaneId: laneId,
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
        <Stack direction="row" spacing={1}>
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
        <Box sx={{ overflowX: "auto", pb: 2 }}>
          <Box sx={{ display: "inline-block", minWidth: "100%" }}>
            {/* Column headers */}
            <Stack direction="row" spacing={2} sx={{ mb: 1 }}>
              {orderedColumns.map((col) => {
                const count = cards.filter((c) => effectiveColumn(c) === col.id).length;
                const over = col.wipLimit != null && count > col.wipLimit;
                return (
                  <Stack
                    key={col.id}
                    direction="row"
                    justifyContent="space-between"
                    alignItems="center"
                    sx={{ width: COL_WIDTH, flexShrink: 0, px: 1, py: 0.5, borderBottom: 2, borderColor: "divider" }}
                  >
                    <Typography fontWeight={600}>{col.name}</Typography>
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

            {/* Swimlane rows */}
            {rows.map((row) => (
              <Box key={row.id ?? "_general"}>
                {row.name && (
                  <Stack
                    direction="row"
                    alignItems="center"
                    spacing={1}
                    sx={{ mt: 1, py: 0.5, borderTop: 1, borderColor: "divider" }}
                  >
                    <ViewWeekIcon fontSize="small" color="action" />
                    <Typography fontWeight={600} color="text.secondary">
                      {row.name}
                    </Typography>
                    {isAdmin && row.id != null && (
                      <IconButton size="small" onClick={() => run(() => deleteSwimlane(row.id!).unwrap())}>
                        <CloseIcon fontSize="inherit" />
                      </IconButton>
                    )}
                  </Stack>
                )}
                <Stack direction="row" spacing={2} alignItems="flex-start">
                  {orderedColumns.map((col) => {
                    const cells = cardsInCell(col.id, row.id);
                    const key = cellKey(col.id, row.id);
                    return (
                      <Paper
                        key={col.id}
                        variant="outlined"
                        onDragOver={(e) => e.preventDefault()}
                        onDrop={() => onDropInCell(col.id, row.id)}
                        sx={{ width: COL_WIDTH, flexShrink: 0, p: 1, mb: 1.5, bgcolor: "grey.100", minHeight: 60 }}
                      >
                        {cells.map((card) => (
                          <Paper
                            key={card.id}
                            draggable={canEdit}
                            onDragStart={() => setDragged(card.id)}
                            onDragEnd={() => setDragged(null)}
                            onDragOver={(e) => e.preventDefault()}
                            onDrop={(e) => {
                              e.stopPropagation();
                              onDropInCell(col.id, row.id, card.id);
                            }}
                            onClick={() => setSelected(card)}
                            sx={{
                              px: 0.75,
                              py: 0.5,
                              mb: 0.75,
                              cursor: "pointer",
                              display: "flex",
                              alignItems: "center",
                              flexWrap: "wrap",
                              gap: 0.5,
                              opacity: dragged === card.id ? 0.4 : 1,
                              "&:hover": { boxShadow: 3 },
                            }}
                          >
                            {/* Compact horizontal layout: everything on one line, wrapping only
                                when the title is long. */}
                            <Chip size="small" color={cardTypeColor(card.type)} label={cardTypeLabel(card.type)} />
                            <Typography
                              variant="body2"
                              fontWeight={500}
                              sx={{ flexGrow: 1, minWidth: 100, lineHeight: 1.3, overflowWrap: "anywhere" }}
                            >
                              {card.title}
                            </Typography>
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
                              <Typography variant="caption" color="text.secondary">
                                💬{card.commentCount}
                              </Typography>
                            )}
                            {card.assignedUserName && (
                              <UserAvatar name={card.assignedUserName} imageUrl={card.assignedUserImageUrl} size={22} />
                            )}
                            <Typography variant="caption" color="text.secondary" sx={{ whiteSpace: "nowrap" }}>
                              {cardRef(card)}
                            </Typography>
                          </Paper>
                        ))}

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
                                  addCard(col.id, row.id);
                                }
                              }}
                            />
                            <Stack direction="row" spacing={1} mt={0.5}>
                              <Button size="small" variant="contained" onClick={() => addCard(col.id, row.id)}>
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
      )}

      <CardEditorDialog
        card={selected}
        members={members}
        sprints={sprints}
        onClose={() => setSelected(null)}
        readOnly={!canEdit}
      />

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
                }).unwrap();
                setNewName("");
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
