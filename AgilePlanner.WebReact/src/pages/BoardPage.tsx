import { Fragment, useCallback, useEffect, useMemo, useState } from "react";
import { Link as RouterLink, useNavigate, useParams, useSearchParams } from "react-router-dom";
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
import AltRouteIcon from "@mui/icons-material/AltRoute";
import ChevronLeftIcon from "@mui/icons-material/ChevronLeft";
import ChevronRightIcon from "@mui/icons-material/ChevronRight";
import CloseIcon from "@mui/icons-material/Close";
import ExpandMoreIcon from "@mui/icons-material/ExpandMore";
import PersonOutlineIcon from "@mui/icons-material/PersonOutlined";
import TuneIcon from "@mui/icons-material/Tune";
import UnfoldLessIcon from "@mui/icons-material/UnfoldLess";
import UnfoldMoreIcon from "@mui/icons-material/UnfoldMore";
import ViewWeekIcon from "@mui/icons-material/ViewWeek";
import {
  useAssignCardUserMutation,
  useCreateCardMutation,
  useCreateColumnMutation,
  useCreateSwimlaneMutation,
  useDeleteColumnMutation,
  useDeleteSwimlaneMutation,
  useGetBoardQuery,
  useGetSprintBoardQuery,
  useGetProjectCardsQuery,
  useGetColumnsQuery,
  useGetMembersQuery,
  useGetProjectQuery,
  useGetSprintsQuery,
  useGetSwimlanesQuery,
  useMoveCardMutation,
  useUpdateColumnMutation,
} from "../store/api";
import { CardType, ProjectRole, type BoardColumnDto, type CardDto, type SprintDto } from "../types";
import { cardRef } from "../labels";
import CardTypeChip from "../components/CardTypeChip";
import { projectFeatures } from "../features";
import { canEditProject } from "../permissions";
import { prefKeys } from "../prefs";
import CardEditorDialog from "../components/CardEditorDialog";
import Expandable from "../components/Expandable";
import WipLimitDialog from "../components/board/WipLimitDialog";
import { cardMenuData, useCardFlagMenu } from "../components/useCardFlagMenu";
import CardMarkers from "../components/CardMarkers";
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

/** Invisible fetcher: loads one active sprint's board columns and reports them up, so the project
 * board can union columns across every active sprint (each has its own board). Rendered only on
 * the project board. */
function SprintColumns({
  sprintId,
  onLoaded,
}: {
  sprintId: number;
  onLoaded: (sprintId: number, columns: BoardColumnDto[]) => void;
}) {
  const { data: board } = useGetSprintBoardQuery(sprintId);
  const { data: columns } = useGetColumnsQuery(board?.id ?? 0, { skip: !board?.id });
  useEffect(() => {
    if (columns) onLoaded(sprintId, columns);
  }, [sprintId, columns, onLoaded]);
  return null;
}

/** Sub-label describing which cards the current board scope shows. A non-sprint project plans
 * dateless "boards" (really sprints), so the noun flips accordingly. */
function scopeLabel(scopeSprint: SprintDto | null, activeSprints: SprintDto[], usesSprints: boolean): string {
  const noun = usesSprints ? "sprint" : "board";
  if (scopeSprint) return scopeSprint.isActive ? `Active ${noun}` : usesSprints ? "Sprint board" : "Board";
  if (activeSprints.length === 0) return `Backlog — no active ${noun}s`;
  return activeSprints.length === 1
    ? `Active ${noun}: ${activeSprints[0].name}`
    : `${activeSprints.length} active ${noun}s`;
}

export default function BoardPage() {
  const boardId = Number(useParams().boardId);
  const navigate = useNavigate();
  const { data: board } = useGetBoardQuery(boardId);
  const projectId = board?.projectId ?? 0;
  const { data: project } = useGetProjectQuery(projectId, { skip: !projectId });
  const { data: sprints = [] } = useGetSprintsQuery(projectId, { skip: !projectId });
  const { data: members = [] } = useGetMembersQuery(projectId, { skip: !projectId });
  const features = projectFeatures(project);
  // A "board" on a non-sprint project is a dateless sprint, so the scoping is identical either
  // way; only the labels differ.
  const usesSprints = features.sprints;

  // The board is a scoped view of the project's cards. The ?sprint= param selects one group's
  // board (a sprint, or a dateless "board"); without it the project board unifies every active
  // group (or the backlog when none are active). Each group has its own columns.
  const [searchParams, setSearchParams] = useSearchParams();
  const scopeSprintId = searchParams.get("sprint") ? Number(searchParams.get("sprint")) : null;

  const activeSprints = useMemo(() => sprints.filter((s) => s.isActive), [sprints]);
  const activeSprintIds = useMemo(() => new Set(activeSprints.map((s) => s.id)), [activeSprints]);
  const scopeSprint = scopeSprintId != null ? sprints.find((s) => s.id === scopeSprintId) ?? null : null;
  // Active groups first for the switcher; every group gets its own board.
  const boardSprints = useMemo(
    () => [...sprints].sort((a, b) => Number(b.isActive) - Number(a.isActive)),
    [sprints],
  );

  // Columns/swimlanes come from the group's own board (auto-created on first view) in group
  // scope, else the project board (the route board).
  const { data: sprintBoard } = useGetSprintBoardQuery(scopeSprintId ?? 0, { skip: scopeSprintId == null });
  const activeBoardId = scopeSprintId != null ? sprintBoard?.id ?? 0 : boardId;
  const { data: columns = [] } = useGetColumnsQuery(activeBoardId, { skip: !activeBoardId });
  const { data: swimlanes = [] } = useGetSwimlanesQuery(activeBoardId, { skip: !activeBoardId });

  const { data: allCards = [] } = useGetProjectCardsQuery(projectId, { skip: !projectId });
  const cards = useMemo(
    () =>
      allCards.filter((c) => {
        if (c.type === CardType.Epic) return false;
        if (scopeSprintId != null) return c.sprintId === scopeSprintId;
        return activeSprints.length > 0 ? c.sprintId != null && activeSprintIds.has(c.sprintId) : c.sprintId == null;
      }),
    [allCards, scopeSprintId, activeSprints, activeSprintIds],
  );

  const selectScope = (value: string) => {
    if (value === "project") setSearchParams({});
    else setSearchParams({ sprint: value });
  };

  const [createColumn] = useCreateColumnMutation();
  const [updateColumn] = useUpdateColumnMutation();
  const [deleteColumn] = useDeleteColumnMutation();
  const [createSwimlane] = useCreateSwimlaneMutation();
  const [deleteSwimlane] = useDeleteSwimlaneMutation();
  const [createCard] = useCreateCardMutation();
  const [moveCard] = useMoveCardMutation();
  const [assignCardUser] = useAssignCardUserMutation();

  const isAdmin = project?.myRole === ProjectRole.Admin;
  const canEdit = canEditProject(project);

  const [dragged, setDragged] = useState<number | null>(null);
  // Where the dragged card would land: opens a gap in that cell (before a card, or at the end).
  const [dropHint, setDropHint] = useState<{ key: string; before: number | null } | null>(null);
  // The cell under the cursor: its whole area highlights so tall cells clearly read as droppable.
  const [hoverCell, setHoverCell] = useState<string | null>(null);
  // Rows are either the configured swimlanes or one lane per assignee; remembered per board.
  const [laneMode, setLaneMode] = useState<"configured" | "assignee">("configured");
  useEffect(() => {
    if (!activeBoardId) return;
    setLaneMode(
      localStorage.getItem(prefKeys.boardLanes(activeBoardId)) === "assignee" ? "assignee" : "configured",
    );
  }, [activeBoardId]);
  const changeLaneMode = (_e: unknown, v: "configured" | "assignee" | null) => {
    if (!v) return;
    setLaneMode(v);
    localStorage.setItem(prefKeys.boardLanes(activeBoardId), v);
  };
  const [selected, setSelected] = useState<CardDto | null>(null);
  const [addCell, setAddCell] = useState<string | null>(null);
  const [newTitle, setNewTitle] = useState("");
  const [colDialog, setColDialog] = useState(false);
  const [laneDialog, setLaneDialog] = useState(false);
  // WIP-limit editor: the column being edited (the dialog owns the input state).
  const [wipCol, setWipCol] = useState<BoardColumnDto | null>(null);
  const [newName, setNewName] = useState("");
  const [newColState, setNewColState] = useState("");
  const [newColWip, setNewColWip] = useState("");
  const [error, setError] = useState<string | null>(null);

  const laneIds = useMemo(() => new Set(swimlanes.map((s) => s.id)), [swimlanes]);

  const lanes = useMemo<Lane[]>(() => {
    if (laneMode === "assignee") {
      // Only people with cards in the current board scope get a lane - a big team on a
      // small board would otherwise be mostly empty rows. (Assign someone new via the
      // card editor; their lane appears with the card.)
      const assignedIds = new Set(cards.map((c) => c.assignedUserId).filter((id): id is string => id != null));
      const userLanes: Lane[] = [];
      const known = new Set<string>();
      for (const m of members) {
        known.add(m.userId);
        if (assignedIds.has(m.userId)) {
          userLanes.push({ key: m.userId, name: m.displayName, laneId: null, userId: m.userId, imageUrl: m.profileImageUrl });
        }
      }
      // Assignees who are no longer members still get a lane so their cards stay visible.
      for (const c of cards) {
        if (c.assignedUserId && !known.has(c.assignedUserId)) {
          known.add(c.assignedUserId);
          userLanes.push({
            key: c.assignedUserId,
            name: c.assignedUserName ?? "Former member",
            laneId: null,
            userId: c.assignedUserId,
            imageUrl: c.assignedUserImageUrl,
          });
        }
      }
      // People alphabetically; the catch-all Unassigned lane pinned to the bottom.
      userLanes.sort((a, b) => (a.name ?? "").localeCompare(b.name ?? "", undefined, { sensitivity: "base" }));
      return [...userLanes, { key: "unassigned", name: "Unassigned", laneId: null, userId: null }];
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

  // On the project board (no scope sprint), show a UNION of columns: the project board's own,
  // then any extra columns from each active sprint's board (deduped by workflow state), so a card
  // whose state only exists as a custom column on some active sprint still lands in a column
  // instead of the orphan panel. The <SprintColumns> fetchers below feed sprintColumnsMap.
  const [sprintColumnsMap, setSprintColumnsMap] = useState<Record<number, BoardColumnDto[]>>({});
  const reportSprintColumns = useCallback((sprintId: number, cols: BoardColumnDto[]) => {
    setSprintColumnsMap((prev) => (prev[sprintId] === cols ? prev : { ...prev, [sprintId]: cols }));
  }, []);
  const { orderedColumns, columnScopes, borrowedIds } = useMemo(() => {
    const state = (c: BoardColumnDto) => c.mappedState ?? c.name;
    const base = [...columns].sort((a, b) => a.position - b.position);
    const none = { orderedColumns: base, columnScopes: {} as Record<number, string[]>, borrowedIds: new Set<number>() };
    if (scopeSprintId != null || activeSprints.length === 0) {
      return none;
    }

    const seen = new Set(base.map(state));
    const extras: BoardColumnDto[] = [];
    for (const s of activeSprints) {
      for (const c of [...(sprintColumnsMap[s.id] ?? [])].sort((a, b) => a.position - b.position)) {
        if (!seen.has(state(c))) {
          seen.add(state(c));
          extras.push(c);
        }
      }
    }
    const merged = extras.length ? [...base, ...extras] : base;
    const borrowed = new Set(extras.map((c) => c.id));

    // Scope designators: EVERY column that isn't on every board of this combined view gets
    // marked with the boards that define it - borrowed sprint columns AND columns that exist
    // only on the project board. Skipped until every active sprint's columns have loaded, so
    // half-loaded data can't mislabel columns.
    const scopes: Record<number, string[]> = {};
    if (activeSprints.every((s) => sprintColumnsMap[s.id] != null)) {
      const boards = [
        { name: "Project board", cols: base },
        ...activeSprints.map((s) => ({ name: s.name, cols: sprintColumnsMap[s.id]! })),
      ];
      for (const c of merged) {
        const definedOn = boards.filter((b) => b.cols.some((col) => state(col) === state(c))).map((b) => b.name);
        if (definedOn.length < boards.length) {
          scopes[c.id] = definedOn;
        }
      }
    } else {
      for (const c of extras) {
        scopes[c.id] = activeSprints
          .filter((s) => (sprintColumnsMap[s.id] ?? []).some((col) => state(col) === state(c)))
          .map((s) => s.name);
      }
    }
    return { orderedColumns: merged, columnScopes: scopes, borrowedIds: borrowed };
  }, [columns, scopeSprintId, activeSprints, sprintColumnsMap]);

  // The board places cards by workflow STATE: a card shows in the column whose mapped state
  // matches its state. Cards whose state no column maps to go to the orphan panel instead
  // of being guessed into a column - so board edits can never mislabel work.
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
      // Server rule violations (board minimums, WIP, program rules) come back as a plain
      // string body - show that instead of a generic message.
      const data = (e as { data?: unknown })?.data;
      setError(typeof data === "string" ? data : e instanceof Error ? e.message : "Something went wrong.");
    }
  };

  // Reordering applies to the board's OWN columns (borrowed sprint columns render after
  // them and are managed on their sprint's board).
  const baseOrder = useMemo(() => [...columns].sort((a, b) => a.position - b.position), [columns]);
  const moveColumn = (colId: number, dir: -1 | 1) => {
    const idx = baseOrder.findIndex((c) => c.id === colId);
    const target = idx + dir;
    if (idx < 0 || target < 0 || target >= baseOrder.length) return;
    const next = [...baseOrder];
    [next[idx], next[target]] = [next[target], next[idx]];
    // Normalize every position to its index while swapping - legacy boards can carry
    // duplicate positions that would otherwise make the swap a no-op.
    void run(async () => {
      await Promise.all(
        next.map((c, i) =>
          c.position === i
            ? Promise.resolve()
            : updateColumn({
                id: c.id,
                body: { name: c.name, position: i, wipLimit: c.wipLimit ?? null, mappedState: c.mappedState ?? null },
              }).unwrap(),
        ),
      );
    });
  };

  // Collapsible swimlanes (per board view; resets when switching boards or lane modes).
  const [collapsedLanes, setCollapsedLanes] = useState<Set<string>>(new Set());
  useEffect(() => setCollapsedLanes(new Set()), [activeBoardId, laneMode]);
  const toggleLane = (key: string) =>
    setCollapsedLanes((prev) => {
      const nextSet = new Set(prev);
      if (nextSet.has(key)) nextSet.delete(key);
      else nextSet.add(key);
      return nextSet;
    });
  const collapsibleLaneKeys = useMemo(() => lanes.filter((l) => l.name).map((l) => l.key), [lanes]);
  const allLanesCollapsed =
    collapsibleLaneKeys.length > 0 && collapsibleLaneKeys.every((k) => collapsedLanes.has(k));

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

  const { openMenu: openCardMenu, menu: cardMenu } = useCardFlagMenu({
    canEdit,
    onOpen: setSelected,
    onError: (e) => setError(e instanceof Error ? e.message : "Something went wrong."),
  });

  const addCard = (columnId: number, lane: Lane) => {
    if (!newTitle.trim() || !board) return;
    void run(async () => {
      await createCard({
        projectId: board.projectId,
        boardId: activeBoardId,
        columnId,
        swimlaneId: laneMode === "configured" ? lane.laneId : null,
        // Adding into an assignee lane creates the card already assigned to that person.
        assignedUserId: laneMode === "assignee" ? lane.userId : null,
        title: newTitle.trim(),
        type: features.defaultCardType,
        // Add into the current scope so the card shows where it was added: the selected sprint,
        // else (project board) the first active sprint, else the backlog.
        sprintId: scopeSprintId ?? activeSprints[0]?.id ?? null,
      }).unwrap();
      setNewTitle("");
      setAddCell(null);
    });
  };

  // In sprint scope the columns come from the sprint's own board, provisioned on first view.
  if (!board || (scopeSprintId != null && !activeBoardId))
    return (
      <Typography sx={{
        color: "text.secondary"
      }}>Loading board…</Typography>
    );

  return (
    <Box>
      {/* Project board only: pull each active sprint's columns so the display can union them. */}
      {scopeSprintId == null &&
        activeSprints.map((s) => <SprintColumns key={s.id} sprintId={s.id} onLoaded={reportSprintColumns} />)}
      <Stack
        direction="row"
        sx={{
          justifyContent: "space-between",
          alignItems: "center",
          flexWrap: "wrap",
          gap: 1,
          mb: 2
        }}>
        <Box>
          <TextField
            select
            size="small"
            value={scopeSprint ? String(scopeSprint.id) : "project"}
            onChange={(e) => selectScope(e.target.value)}
            sx={{ minWidth: 240, "& .MuiSelect-select": { fontWeight: 600 } }}
            aria-label="Select board"
          >
            <MenuItem value="project">Project board</MenuItem>
            {boardSprints.map((s) => (
              <MenuItem key={s.id} value={String(s.id)}>
                {s.name}
                {s.isActive ? " · active" : ""}
              </MenuItem>
            ))}
          </TextField>
          <Typography
            variant="caption"
            sx={{
              color: "text.secondary",
              display: "block",
              mt: 0.5
            }}>
            {scopeLabel(scopeSprint, activeSprints, usesSprints)}
          </Typography>
        </Box>
        <Stack
          direction="row"
          spacing={1}
          sx={{
            alignItems: "center",
            flexWrap: "wrap"
          }}>
          <ToggleButtonGroup size="small" exclusive value={laneMode} onChange={changeLaneMode} aria-label="Swimlane mode">
            <ToggleButton value="configured" sx={{ px: 1.5, textTransform: "none" }}>
              Swimlanes
            </ToggleButton>
            <ToggleButton value="assignee" sx={{ px: 1.5, textTransform: "none" }}>
              By assignee
            </ToggleButton>
          </ToggleButtonGroup>
          {collapsibleLaneKeys.length > 1 && (
            <Tooltip title={allLanesCollapsed ? "Expand all swimlanes" : "Collapse all swimlanes"}>
              <IconButton
                size="small"
                onClick={() => setCollapsedLanes(allLanesCollapsed ? new Set() : new Set(collapsibleLaneKeys))}
                aria-label={allLanesCollapsed ? "Expand all swimlanes" : "Collapse all swimlanes"}
              >
                {allLanesCollapsed ? <UnfoldMoreIcon fontSize="small" /> : <UnfoldLessIcon fontSize="small" />}
              </IconButton>
            </Tooltip>
          )}
          <Button size="small" component={RouterLink} to={`/projects/${board.projectId}`}>
            {usesSprints ? "Backlog & sprints" : "Backlog & boards"}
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
        <Typography sx={{
          color: "text.secondary"
        }}>
          This board has no columns yet. {isAdmin ? "Add one to get started." : "An admin needs to add columns."}
        </Typography>
      ) : (
        <Stack direction="row" spacing={2} sx={{
          alignItems: "flex-start"
        }}>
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
                // `from` marks any column not defined on every board of the combined view
                // (including project-board-only ones); `borrowed` = the column belongs to a
                // sprint's board, so it can't be deleted or edited from here.
                const from = columnScopes[col.id];
                const borrowed = borrowedIds.has(col.id);
                return (
                  <Stack
                    key={col.id}
                    direction="row"
                    sx={{
                      justifyContent: "space-between",
                      alignItems: "center",
                      width: COL_WIDTH,
                      flexShrink: 0,
                      px: 1,
                      py: 0.5,
                      borderBottom: 2,
                      borderColor: "divider",
                      ...(from ? { borderTop: 3, borderTopColor: "secondary.main", bgcolor: "action.hover" } : {})
                    }}>
                    <Box sx={{ minWidth: 0 }}>
                      <Stack
                        direction="row"
                        spacing={0.5}
                        sx={{
                          alignItems: "center",
                          minWidth: 0
                        }}>
                        {from && (
                          <Tooltip title={`Not on every board in this combined view — only defined on: ${from.join(", ")}`}>
                            <AltRouteIcon fontSize="inherit" color="secondary" />
                          </Tooltip>
                        )}
                        <Typography noWrap sx={{
                          fontWeight: 600
                        }}>
                          {col.name}
                        </Typography>
                      </Stack>
                      {from ? (
                        <Tooltip title={from.join(", ")}>
                          <Typography variant="caption" color="secondary" noWrap sx={{
                            display: "block"
                          }}>
                            Only on: {from.join(", ")}
                          </Typography>
                        </Tooltip>
                      ) : (
                        columnState(col) !== col.name && (
                          <Typography
                            variant="caption"
                            noWrap
                            sx={{
                              color: "text.secondary",
                              display: "block"
                            }}>
                            State: {columnState(col)}
                          </Typography>
                        )
                      )}
                    </Box>
                    <Stack direction="row" spacing={0.5} sx={{
                      alignItems: "center"
                    }}>
                      <Tooltip
                        title={
                          col.wipLimit != null
                            ? `${count} of ${col.wipLimit} WIP limit${features.hardWip ? " (enforced)" : " (advisory)"}`
                            : `${count} item${count === 1 ? "" : "s"}`
                        }
                      >
                        <Chip
                          size="small"
                          color={over ? "error" : "default"}
                          label={col.wipLimit != null ? `${count} / ${col.wipLimit}` : count}
                        />
                      </Tooltip>
                      {isAdmin && !borrowed && (() => {
                        const baseIndex = baseOrder.findIndex((c) => c.id === col.id);
                        const atMinimum = baseOrder.length <= 2;
                        return (
                          <>
                            <IconButton
                              size="small"
                              title="Move left"
                              disabled={baseIndex <= 0}
                              onClick={() => moveColumn(col.id, -1)}
                            >
                              <ChevronLeftIcon fontSize="inherit" />
                            </IconButton>
                            <IconButton
                              size="small"
                              title="Move right"
                              disabled={baseIndex < 0 || baseIndex >= baseOrder.length - 1}
                              onClick={() => moveColumn(col.id, 1)}
                            >
                              <ChevronRightIcon fontSize="inherit" />
                            </IconButton>
                            <Tooltip title="Set WIP limit">
                              <IconButton
                                size="small"
                                onClick={() => setWipCol(col)}
                              >
                                <TuneIcon fontSize="inherit" />
                              </IconButton>
                            </Tooltip>
                            <IconButton
                              size="small"
                              title={atMinimum ? "Boards need at least two columns" : "Delete column"}
                              disabled={atMinimum}
                              onClick={() => run(() => deleteColumn(col.id).unwrap())}
                            >
                              <CloseIcon fontSize="inherit" />
                            </IconButton>
                          </>
                        );
                      })()}
                    </Stack>
                  </Stack>
                );
              })}
            </Stack>

            {/* Lane rows: configured swimlanes, or one row per assignee. Named lanes collapse
                (click the header or the chevron); the unnamed single-lane view stays open. */}
            {lanes.map((lane) => {
              const laneCollapsed = lane.name != null && collapsedLanes.has(lane.key);
              const laneCount = laneCollapsed ? cards.filter((c) => inLane(c, lane)).length : 0;
              return (
                <Box key={lane.key}>
                  {lane.name && (
                    <Stack
                      direction="row"
                      spacing={1}
                      onClick={() => toggleLane(lane.key)}
                      sx={{
                        alignItems: "center",
                        mt: 1,
                        py: 0.5,
                        borderTop: 1,
                        borderColor: "divider",
                        cursor: "pointer",
                        "&:hover": { bgcolor: "action.hover" }
                      }}>
                      <IconButton size="small" sx={{ p: 0 }} aria-label={laneCollapsed ? "Expand swimlane" : "Collapse swimlane"}>
                        {laneCollapsed ? <ChevronRightIcon fontSize="small" /> : <ExpandMoreIcon fontSize="small" />}
                      </IconButton>
                      {laneMode === "assignee" ? (
                        lane.userId ? (
                          <UserAvatar name={lane.name} imageUrl={lane.imageUrl} size={22} tooltip={false} />
                        ) : (
                          <PersonOutlineIcon fontSize="small" color="action" />
                        )
                      ) : (
                        <ViewWeekIcon fontSize="small" color="action" />
                      )}
                      <Typography
                        sx={{
                          fontWeight: 600,
                          color: "text.secondary"
                        }}>
                        {lane.name}
                      </Typography>
                      {laneCollapsed && (
                        <Chip size="small" label={`${laneCount} item${laneCount === 1 ? "" : "s"}`} />
                      )}
                      {/* Always deletable - the implicit General lane keeps the board from
                          ever going laneless. */}
                      {laneMode === "configured" && isAdmin && lane.laneId != null && (
                        <IconButton
                          size="small"
                          title="Delete swimlane"
                          onClick={(e) => {
                            e.stopPropagation();
                            void run(() => deleteSwimlane(lane.laneId!).unwrap());
                          }}
                        >
                          <CloseIcon fontSize="inherit" />
                        </IconButton>
                      )}
                    </Stack>
                  )}
                  <Expandable open={!laneCollapsed}>
                  {/* Cells stretch to the tallest column in the row so every column is an
                      equally tall drop target, not just the fullest one. */}
                  <Stack direction="row" spacing={2} sx={{
                    alignItems: "stretch"
                  }}>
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
                            // The insertion gap only shows for same-cell reorders - cross-cell
                            // drops keep the card's rank, so a positional preview would lie.
                            if (!isSameCell(col.id, lane)) {
                              if (dropHint != null) setDropHint(null);
                              return;
                            }
                            // Resolve the insertion point from the cursor position against card
                            // midpoints - gaps, margins, and cell background all resolve to a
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
                              // Same cell, no position indicated -> nothing to do.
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
                            bgcolor: hoverCell === key ? "board.highlight" : "board.cell",
                            // Outline (not border) so the highlight doesn't shift the layout.
                            outline: (t) => (hoverCell === key ? `2px solid ${t.palette.primary.main}` : "none"),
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
                              {...cardMenuData(card)}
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
                                bgcolor: card.isFlagged ? "board.flagged" : undefined,
                                borderLeft: (t) => (card.isBlocked ? `3px solid ${t.palette.error.main}` : undefined),
                                "&:hover": { boxShadow: 3 },
                              }}
                            >
                              {/* Fixed-size card: three stable rows; overflowing content is
                                  clipped/ellipsized so every card has the same footprint. */}
                              <Stack
                                direction="row"
                                spacing={0.5}
                                sx={{
                                  alignItems: "center",
                                  flexShrink: 0
                                }}>
                                <CardTypeChip card={card} />
                                <Typography
                                  variant="caption"
                                  sx={{
                                    color: "text.secondary",
                                    whiteSpace: "nowrap"
                                  }}>
                                  {cardRef(card)}
                                </Typography>
                                <CardMarkers card={card} />
                                <Box sx={{ flexGrow: 1 }} />
                                {card.assignedUserName && (
                                  <UserAvatar name={card.assignedUserName} imageUrl={card.assignedUserImageUrl} size={22} />
                                )}
                              </Stack>
                              <Typography
                                variant="body2"
                                sx={{
                                  fontWeight: 500,
                                  mt: 0.5,
                                  flexGrow: 1,
                                  lineHeight: 1.3,
                                  overflow: "hidden",
                                  display: "-webkit-box",
                                  WebkitLineClamp: 2,
                                  WebkitBoxOrient: "vertical",
                                  overflowWrap: "anywhere"
                                }}>
                                {card.title}
                              </Typography>
                              <Stack
                                direction="row"
                                spacing={0.5}
                                sx={{
                                  alignItems: "center",
                                  flexShrink: 0,
                                  overflow: "hidden",
                                  minHeight: 24
                                }}>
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
                                  <Typography
                                    variant="caption"
                                    sx={{
                                      color: "text.secondary",
                                      whiteSpace: "nowrap"
                                    }}>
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
                              <Stack direction="row" spacing={1} sx={{
                                mt: 0.5
                              }}>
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
                  </Expandable>
                </Box>
              );
            })}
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
              bgcolor: "board.bucket",
              maxHeight: { md: "calc(100vh - 180px)" },
              overflowY: "auto",
            }}
          >
            <Typography sx={{
              fontWeight: 600
            }}>Off-board tasks</Typography>
            <Typography
              variant="caption"
              sx={{
                color: "text.secondary",
                display: "block",
                mb: 1
              }}>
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
                  {...cardMenuData(card)}
                  sx={{
                    p: 1,
                    cursor: "pointer",
                    opacity: dragged === card.id ? 0.4 : 1,
                    "&:hover": { boxShadow: 2 },
                  }}
                >
                  <Stack
                    direction="row"
                    spacing={0.5}
                    useFlexGap
                    sx={{
                      alignItems: "center",
                      flexWrap: "wrap"
                    }}>
                    <CardTypeChip card={card} />
                    <Chip size="small" variant="outlined" color="warning" label={card.state} />
                  </Stack>
                  <Typography
                    variant="body2"
                    sx={{
                      fontWeight: 500,
                      mt: 0.5,
                      overflowWrap: "anywhere"
                    }}>
                    {card.title}
                  </Typography>
                  <Typography variant="caption" sx={{
                    color: "text.secondary"
                  }}>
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
        onClose={() => setSelected(null)}
        readOnly={!canEdit}
      />

      {/* Right-click flag/blocked menu for board cards */}
      {cardMenu}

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
          <TextField
            fullWidth
            type="number"
            label="WIP limit (optional)"
            value={newColWip}
            onChange={(e) => setNewColWip(e.target.value)}
            placeholder="No limit"
            slotProps={{ htmlInput: { min: 1 } }}
            helperText="Maximum items in the column; editable later by clicking the column's count chip."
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
                  boardId: activeBoardId,
                  name: newName.trim(),
                  position: columns.length === 0 ? 0 : Math.max(...columns.map((c) => c.position)) + 1,
                  mappedState: newColState.trim() || null,
                  wipLimit: newColWip !== "" && Number(newColWip) >= 1 ? Number(newColWip) : null,
                }).unwrap();
                setNewName("");
                setNewColState("");
                setNewColWip("");
                setColDialog(false);
              })
            }
          >
            Add
          </Button>
        </DialogActions>
      </Dialog>

      {/* WIP-limit dialog: view/set/clear a column's limit. */}
      {wipCol && (
        <WipLimitDialog key={wipCol.id} column={wipCol} hardWip={features.hardWip} onClose={() => setWipCol(null)} onError={(e) => setError(e instanceof Error ? e.message : "Something went wrong.")} />
      )}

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
                  boardId: activeBoardId,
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
