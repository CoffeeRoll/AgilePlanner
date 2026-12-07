import { Fragment, useCallback, useEffect, useMemo, useRef, useState, type UIEvent } from "react";
import { useAdjustOnChange } from "../hooks/useAdjustOnChange";
import { ON_ITS_SIDE, PHONE_TOP_BAR, useIsPhone } from "../hooks/useIsPhone";
import { dragSource } from "../pointerDrag";
import { Link as RouterLink, useNavigate, useParams, useSearchParams } from "react-router-dom";
import {
  Alert,
  Box,

  Button,
  Chip,
  DialogActions,
  DialogContent,
  DialogTitle,
  IconButton,
  MenuItem,
  Paper,
  Stack,
  Tab,
  Tabs,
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
import ChatBubbleOutlinedIcon from "@mui/icons-material/ChatBubbleOutlined";
import ViewWeekIcon from "@mui/icons-material/ViewWeek";
import {
  useAssignCardUserMutation,
  useCreateColumnMutation,
  useCreateSwimlaneMutation,
  useDeleteColumnMutation,
  useDeleteSwimlaneMutation,
  useGetBoardsByProjectQuery,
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
import { ProjectRole, ProjectType, type BoardColumnDto, type CardDto, type SprintDto } from "../types";
import { cardRef } from "../labels";
import CardMenuButton from "../components/CardMenuButton";
import CardTypeChip from "../components/CardTypeChip";
import { projectFeatures } from "../features";
import { canEditProject } from "../permissions";
import { BACKLOG, type Destination } from "../quickAdd";
import { columnTargets } from "../moveTargets";
import { prefKeys } from "../prefs";
import ResponsiveCardEditor from "../components/ResponsiveCardEditor";
import QuickAddDialog from "../components/QuickAddDialog";
import Expandable from "../components/Expandable";
import WipLimitDialog from "../components/board/WipLimitDialog";
import { columnAtScroll, projectBoard } from "../boards";
import { cardMenuData, useCardFlagMenu } from "../components/useCardFlagMenu";
import CardMarkers from "../components/CardMarkers";
import ChecklistBadge from "../components/ChecklistBadge";
import DropSlot from "../components/DropSlot";
import UserAvatar from "../components/UserAvatar";
import { readPref, writePref } from "../storage";
import SlotHost from "../components/SlotHost";
import { CoreSlots, type BoardSlotContext } from "../plugin-sdk/coreSlots";
import { formatList } from "../format";
import { i18n } from "../i18n";
import { useTranslation } from "react-i18next";
import { apiErrorMessage } from "../apiError";
import ResponsiveDialog from "../components/ResponsiveDialog";

const COL_WIDTH = 280;
/**
 * A column's width on a phone: most of the board's scroll box (`cqw`, that box being a size
 * container there), so one column fills an upright screen with the next peeking in at its edge,
 * and a swipe moves to it. On its side, where the box is twice as wide, a column stops at 360px,
 * so two show with a third peeking in (Specs/MobileLayout.md D2). A desktop's is COL_WIDTH.
 */
const PHONE_COLUMN_WIDTH = "min(85cqw, 360px)";
/** The height of a phone board's column tabs, a touch target's (D7); the headers stick under them. */
const PHONE_TABS_HEIGHT = 44;
/**
 * A phone's board is as tall as the screen under the top bar, whose height depends on which way
 * up the phone is (PHONE_TOP_BAR). Capped, it is a scroll box both ways, so the column headers
 * stick to its top as they do on a desktop; once the page has scrolled it into view, the board
 * fills the screen.
 */
const phoneBoardHeight = (topBar: number) => `calc(100dvh - ${topBar}px - env(safe-area-inset-top))`;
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
  // A phrase per noun rather than one with the noun swapped in, and plurals the catalog's way:
  // "sprint" + "s" is English, and the two nouns need not decline alike anywhere else.
  if (scopeSprint) {
    if (scopeSprint.isActive) {
      return usesSprints ? i18n.t("board.scope.activeSprint") : i18n.t("board.scope.activeBoard");
    }
    return usesSprints ? i18n.t("board.scope.sprintBoard") : i18n.t("board.scope.board");
  }
  if (activeSprints.length === 0) {
    return usesSprints ? i18n.t("board.scope.noActiveSprints") : i18n.t("board.scope.noActiveBoards");
  }
  if (activeSprints.length === 1) {
    const name = activeSprints[0].name;
    return usesSprints ? i18n.t("board.scope.oneActiveSprint", { name }) : i18n.t("board.scope.oneActiveBoard", { name });
  }
  const count = activeSprints.length;
  return usesSprints ? i18n.t("board.scope.activeSprints", { count }) : i18n.t("board.scope.activeBoards", { count });
}

export default function BoardPage() {
  const projectId = Number(useParams().projectId);
  const navigate = useNavigate();
  const { t } = useTranslation();
  const isPhone = useIsPhone();
  // The project's own board; a sprint's board is reached through ?sprint= below.
  const { data: boards = [] } = useGetBoardsByProjectQuery(projectId, { skip: !projectId });
  const board = projectBoard(boards);
  const boardId = board?.id ?? 0;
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
        // Only work goes on a board: containers and markers have pages of their own.
        if (!c.schedulable) return false;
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
  const [moveCard] = useMoveCardMutation();
  const [assignCardUser] = useAssignCardUserMutation();

  const isAdmin = project?.myRole === ProjectRole.Admin;
  // Changing the board itself, its columns, lanes and WIP limits, is desk work: a phone moves and
  // opens cards, and leaves the board as it is (Specs/MobileLayout.md D12).
  const editsBoard = isAdmin && !isPhone;
  const columnWidth = isPhone ? PHONE_COLUMN_WIDTH : COL_WIDTH;
  const canEdit = canEditProject(project);

  const [dragged, setDragged] = useState<number | null>(null);
  // A phone's board: the scroll box, and the column its tabs mark as the one on screen.
  const boardBox = useRef<HTMLDivElement>(null);
  const [phoneColumn, setPhoneColumn] = useState(0);
  // Where the dragged card would land: opens a gap in that cell (before a card, or at the end).
  const [dropHint, setDropHint] = useState<{ key: string; before: number | null } | null>(null);
  // The cell under the cursor: its whole area highlights so tall cells clearly read as droppable.
  const [hoverCell, setHoverCell] = useState<string | null>(null);
  // Rows are either the configured swimlanes or one lane per assignee; remembered per board.
  const [laneMode, setLaneMode] = useState<"configured" | "assignee">("configured");
  useAdjustOnChange([activeBoardId], () => {
    if (!activeBoardId) return;
    setLaneMode(
      readPref(prefKeys.boardLanes(activeBoardId)) === "assignee" ? "assignee" : "configured",
    );
  });
  const changeLaneMode = (_e: unknown, v: "configured" | "assignee" | null) => {
    if (!v) return;
    setLaneMode(v);
    writePref(prefKeys.boardLanes(activeBoardId), v);
  };
  const [selected, setSelected] = useState<CardDto | null>(null);
  // The cell whose "+" was pressed; null closes the dialog. Replaces the inline title-only
  // form, which could only ever create the project's default type (Specs/QuickAdd.md).
  const [quickAdd, setQuickAdd] = useState<Destination | null>(null);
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
            name: c.assignedUserName ?? t("board.lanes.formerMember"),
            laneId: null,
            userId: c.assignedUserId,
            imageUrl: c.assignedUserImageUrl,
          });
        }
      }
      // People alphabetically; the catch-all Unassigned lane pinned to the bottom.
      userLanes.sort((a, b) => (a.name ?? "").localeCompare(b.name ?? "", undefined, { sensitivity: "base" }));
      return [...userLanes, { key: "unassigned", name: t("board.lanes.unassigned"), laneId: null, userId: null }];
    }
    if (swimlanes.length === 0) {
      return [{ key: "general", name: null, laneId: null, userId: null }];
    }
    return [
      { key: "general", name: t("board.lanes.general"), laneId: null, userId: null },
      ...[...swimlanes]
        .sort((a, b) => a.position - b.position)
        .map((s) => ({ key: `lane-${s.id}`, name: s.name, laneId: s.id, userId: null })),
    ];
  }, [laneMode, members, cards, swimlanes, t]);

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
        { name: t("board.projectBoard"), cols: base },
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
  }, [columns, scopeSprintId, activeSprints, sprintColumnsMap, t]);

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
  const isInCell = (id: number | null, columnId: number, lane: Lane): boolean => {
    const d = cards.find((c) => c.id === id);
    return d != null && cardColumn(d) === columnId && inLane(d, lane);
  };
  const isSameCell = (columnId: number, lane: Lane): boolean => isInCell(dragged, columnId, lane);

  // The lane a card sits in, for a move that changes only its column. Every card has one; the
  // fallback keeps its own placement should that ever not hold.
  const laneOf = (card: CardDto): Lane =>
    lanes.find((l) => inLane(card, l)) ?? {
      key: "",
      name: null,
      laneId: card.swimlaneId ?? null,
      userId: card.assignedUserId ?? null,
    };

  const run = async (fn: () => Promise<unknown>) => {
    setError(null);
    try {
      await fn();
    } catch (e) {
      // Server rule violations (board minimums, WIP, program rules) carry the server's own
      // message - show that instead of a generic one.
      setError(apiErrorMessage(e));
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
  useAdjustOnChange([activeBoardId, laneMode], () => setCollapsedLanes(new Set()));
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
    const id = dragged;
    setDragged(null);
    moveIntoCell(id, columnId, lane, beforeCardId);
  };

  // Moves a card into a cell: what a drop does, and what "Move to..." does on a phone.
  const moveIntoCell = (id: number, columnId: number, lane: Lane, beforeCardId?: number) => {
    const draggedCard = cards.find((c) => c.id === id);
    // Kanban projects treat WIP limits as hard: block moves into a full column
    // (moving within the same column is always fine).
    if (features.hardWip) {
      const target = orderedColumns.find((c) => c.id === columnId);
      const alreadyThere = draggedCard != null && cardColumn(draggedCard) === columnId;
      if (target?.wipLimit != null && !alreadyThere) {
        const count = cards.filter((c) => cardColumn(c) === columnId).length;
        if (count >= target.wipLimit) {
          setError(t("board.wip.atLimit", { column: target.name, limit: target.wipLimit }));
          return;
        }
      }
    }
    // Only same-cell drags reposition; cross-cell drops send a null index so the server
    // slots the card in by its existing sort order.
    let targetIndex: number | null = null;
    if (isInCell(id, columnId, lane)) {
      const ordered = cardsInCell(columnId, lane).filter((c) => c.id !== id);
      const before = beforeCardId != null ? ordered.findIndex((c) => c.id === beforeCardId) : -1;
      targetIndex = before >= 0 ? before : ordered.length;
    }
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
    onError: (e) => setError(apiErrorMessage(e)),
    // The columns on screen, the card keeping its lane, as when it is dropped in another column.
    move: {
      targets: (card) => [
        {
          title: "",
          targets: columnTargets(
            orderedColumns,
            cardColumn(card),
            (columnId) => cards.filter((c) => cardColumn(c) === columnId).length,
            features.hardWip,
          ),
        },
      ],
      onMove: (card, destination) => {
        if (destination.kind === "column") moveIntoCell(card.id, destination.columnId, laneOf(card));
      },
    },
  });

  /**
   * The destination for a cell's "+". The resolution here is the reason the board keeps its own
   * function rather than passing a bare column id: which lane field is set depends on the lane
   * mode, and the sprint comes from the board's current scope rather than the card.
   */
  const cellDestination = (columnId: number, lane: Lane, columnName: string): Destination => ({
    kind: "boardCell",
    boardId: activeBoardId,
    columnId,
    swimlaneId: laneMode === "configured" ? lane.laneId : null,
    // Adding into an assignee lane creates the card already assigned to that person.
    assignedUserId: laneMode === "assignee" ? lane.userId : null,
    // Add into the current scope so the card shows where it was added: the selected sprint,
    // else (project board) the first active sprint, else the backlog.
    sprintId: scopeSprintId ?? activeSprints[0]?.id ?? null,
    label: columnName,
  });

  // A phone's column tabs follow the board as it is swiped, and a tap on one scrolls the board to
  // its column (Specs/MobileLayout.md D2). Columns are measured as laid out, so the step from one
  // to the next is whatever the peek and the gap make it.
  const columnHeaders = (box: HTMLElement) => Array.from(box.querySelectorAll<HTMLElement>("[data-column-header]"));
  const onBoardScroll = (e: UIEvent<HTMLDivElement>) => {
    const box = e.currentTarget;
    const [first, second] = columnHeaders(box);
    const step = first && second ? second.getBoundingClientRect().left - first.getBoundingClientRect().left : box.clientWidth;
    setPhoneColumn(columnAtScroll(box.scrollLeft, box.scrollWidth - box.clientWidth, step, orderedColumns.length));
  };
  const showColumn = (index: number) => {
    const box = boardBox.current;
    const header = box ? columnHeaders(box)[index] : undefined;
    if (!box || !header) return;
    setPhoneColumn(index);
    box.scrollTo({ left: box.scrollLeft + header.getBoundingClientRect().left - box.getBoundingClientRect().left, behavior: "smooth" });
  };

  // In sprint scope the columns come from the sprint's own board, provisioned on first view.
  if (!board || (scopeSprintId != null && !activeBoardId))
    return (
      <Typography sx={{
        color: "text.secondary"
      }}>{t("board.loading")}</Typography>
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
            // On the select itself: an aria-label on the field lands on its wrapper, and leaves
            // the combobox a screen reader reaches with no name.
            slotProps={{ htmlInput: { "aria-label": t("board.select") } }}
          >
            <MenuItem value="project">{t("board.projectBoard")}</MenuItem>
            {boardSprints.map((s) => (
              <MenuItem key={s.id} value={String(s.id)}>
                {s.name}
                {s.isActive ? ` · ${t("board.activeSuffix")}` : ""}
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
          <ToggleButtonGroup size="small" exclusive value={laneMode} onChange={changeLaneMode} aria-label={t("board.lanes.mode")}>
            <ToggleButton value="configured" sx={{ px: 1.5, textTransform: "none" }}>
              {t("board.lanes.configured")}
            </ToggleButton>
            <ToggleButton value="assignee" sx={{ px: 1.5, textTransform: "none" }}>
              {t("board.lanes.byAssignee")}
            </ToggleButton>
          </ToggleButtonGroup>

          <SlotHost<BoardSlotContext>
            slot={CoreSlots.BoardToolbar}
            context={{ projectId, boardId: activeBoardId, canEdit }}
          />
          {collapsibleLaneKeys.length > 1 && (
            <Tooltip title={allLanesCollapsed ? t("board.lanes.expandAll") : t("board.lanes.collapseAll")}>
              <IconButton
                size="small"
                onClick={() => setCollapsedLanes(allLanesCollapsed ? new Set() : new Set(collapsibleLaneKeys))}
                aria-label={allLanesCollapsed ? t("board.lanes.expandAll") : t("board.lanes.collapseAll")}
              >
                {allLanesCollapsed ? <UnfoldMoreIcon fontSize="small" /> : <UnfoldLessIcon fontSize="small" />}
              </IconButton>
            </Tooltip>
          )}
          {/* A phone reaches planning from the menu, and keeps the header to one row. */}
          {!isPhone && (
            <Button size="small" component={RouterLink} to={`/projects/${projectId}`}>
              {usesSprints ? t("board.backlogSprints") : t("board.backlogBoards")}
            </Button>
          )}
          {editsBoard && (
            <>
              <Button size="small" variant="outlined" startIcon={<AddIcon />} onClick={() => setColDialog(true)}>
                {t("board.addColumnButton")}
              </Button>
              <Button size="small" variant="outlined" startIcon={<AddIcon />} onClick={() => setLaneDialog(true)}>
                {t("board.addSwimlaneButton")}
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
          {t("board.empty")} {editsBoard ? t("board.emptyAdmin") : t("board.emptyMember")}
        </Typography>
      ) : (
        // On a phone the off-board cards go under the board rather than beside it, and the board
        // stretches to the page's width, which its columns take theirs from.
        <Stack direction={isPhone ? "column" : "row"} spacing={2} sx={{
          alignItems: isPhone ? "stretch" : "flex-start"
        }}>
        {/* The board is its own scroll container (capped to the viewport) so the column
            headers can stick to its top while scrolling down. On a phone it also snaps, one
            column per screen with the next peeking in (Specs/MobileLayout.md D2). */}
        <Box
          ref={boardBox}
          onScroll={isPhone ? onBoardScroll : undefined}
          sx={{
            overflow: "auto",
            pb: 2,
            flexGrow: 1,
            minWidth: 0,
            ...(isPhone
              ? {
                  maxHeight: phoneBoardHeight(PHONE_TOP_BAR.upright),
                  [ON_ITS_SIDE]: { maxHeight: phoneBoardHeight(PHONE_TOP_BAR.onItsSide) },
                }
              : { maxHeight: { xs: "none", md: "calc(100vh - 180px)" } }),
            containerType: isPhone ? "inline-size" : "normal",
            // Not while a card is dragged: a snapping box springs back from each small step the
            // edge scrolling takes. It settles on a column again once the card is down.
            scrollSnapType: isPhone && dragged == null ? "x mandatory" : "none",
          }}
        >
          <Box sx={{ display: "inline-block", minWidth: "100%" }}>
            {/* A phone's column tabs: every column's name and count, each one tap away. They stay
                at the box's top and left edge as the columns swipe past under them. */}
            {isPhone && (
              <Tabs
                value={Math.min(phoneColumn, orderedColumns.length - 1)}
                onChange={(_, index: number) => showColumn(index)}
                variant="scrollable"
                scrollButtons={false}
                aria-label={t("board.column.tabs")}
                sx={{
                  position: "sticky",
                  top: 0,
                  left: 0,
                  zIndex: 3,
                  width: "100cqw",
                  minHeight: PHONE_TABS_HEIGHT,
                  bgcolor: "background.default",
                }}
              >
                {orderedColumns.map((col) => (
                  <Tab
                    key={col.id}
                    label={
                      <span>
                        {col.name}{" "}
                        <Box component="span" sx={{ ml: 0.5, color: "text.secondary" }}>
                          {cards.filter((c) => cardColumn(c) === col.id).length}
                        </Box>
                      </span>
                    }
                    sx={{ minHeight: PHONE_TABS_HEIGHT, minWidth: 0, px: 1.5, textTransform: "none" }}
                  />
                ))}
              </Tabs>
            )}
            {/* Column headers: sticky vertically, but scroll horizontally with the columns. On a
                phone they stick under the tabs. */}
            <Stack
              direction="row"
              spacing={2}
              sx={{ mb: 1, position: "sticky", top: isPhone ? PHONE_TABS_HEIGHT : 0, zIndex: 2, bgcolor: "background.default" }}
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
                    data-column-header
                    direction="row"
                    sx={{
                      justifyContent: "space-between",
                      alignItems: "center",
                      width: columnWidth,
                      flexShrink: 0,
                      // Only a phone's board snaps, so these do nothing on a desktop. A swipe
                      // stops at the next column rather than flying past several.
                      scrollSnapAlign: "start",
                      scrollSnapStop: "always",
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
                          <Tooltip title={t("board.column.notEverywhere", { boards: formatList(from) })}>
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
                        <Tooltip title={formatList(from)}>
                          <Typography variant="caption" color="secondary" noWrap sx={{
                            display: "block"
                          }}>
                            {t("board.column.onlyOn", { boards: formatList(from) })}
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
                            {t("board.column.state", { state: columnState(col) })}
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
                            ? features.hardWip
                              ? t("board.column.wipEnforced", { count, limit: col.wipLimit })
                              : t("board.column.wipAdvisory", { count, limit: col.wipLimit })
                            : t("board.items", { count })
                        }
                      >
                        <Chip
                          size="small"
                          color={over ? "error" : "default"}
                          label={col.wipLimit != null ? `${count} / ${col.wipLimit}` : count}
                        />
                      </Tooltip>
                      {editsBoard && !borrowed && (() => {
                        const baseIndex = baseOrder.findIndex((c) => c.id === col.id);
                        const atMinimum = baseOrder.length <= 2;
                        return (
                          <>
                            {/* Each named for its column as well as its action: a screen reader
                                reaches them one after another across every column. */}
                            <IconButton
                              size="small"
                              title={t("board.column.moveLeft")}
                              aria-label={t("board.column.moveLeftNamed", { column: col.name })}
                              disabled={baseIndex <= 0}
                              onClick={() => moveColumn(col.id, -1)}
                            >
                              <ChevronLeftIcon fontSize="inherit" />
                            </IconButton>
                            <IconButton
                              size="small"
                              title={t("board.column.moveRight")}
                              aria-label={t("board.column.moveRightNamed", { column: col.name })}
                              disabled={baseIndex < 0 || baseIndex >= baseOrder.length - 1}
                              onClick={() => moveColumn(col.id, 1)}
                            >
                              <ChevronRightIcon fontSize="inherit" />
                            </IconButton>
                            <Tooltip title={t("board.column.setWip")}>
                              <IconButton
                                size="small"
                                aria-label={t("board.column.setWipNamed", { column: col.name })}
                                onClick={() => setWipCol(col)}
                              >
                                <TuneIcon fontSize="inherit" />
                              </IconButton>
                            </Tooltip>
                            <IconButton
                              size="small"
                              title={atMinimum ? t("board.column.minimum") : t("board.column.delete")}
                              aria-label={t("board.column.deleteNamed", { column: col.name })}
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
                        "&:hover": { bgcolor: "action.hover" },
                        // On a phone the lane's name stays at the left edge, one screen wide, as
                        // the columns swipe past under it.
                        position: isPhone ? "sticky" : "static",
                        left: 0,
                        width: isPhone ? "100cqw" : "auto",
                      }}>
                      <IconButton size="small" sx={{ p: 0 }} aria-label={laneCollapsed ? t("board.lanes.expand", { lane: lane.name }) : t("board.lanes.collapse", { lane: lane.name })}>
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
                        <Chip size="small" label={t("board.items", { count: laneCount })} />
                      )}
                      {/* Always deletable - the implicit General lane keeps the board from
                          ever going laneless. */}
                      {laneMode === "configured" && editsBoard && lane.laneId != null && (
                        <IconButton
                          size="small"
                          title={t("board.lanes.delete")}
                          aria-label={t("board.lanes.deleteNamed", { lane: lane.name })}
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
                          // Named for its column, and its lane when the board has lanes, so a screen
                          // reader (and the end-to-end tests) can tell one cell from another.
                          role="group"
                          aria-label={lane.name ? `${col.name}, ${lane.name}` : col.name}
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
                            width: columnWidth,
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
                              {...dragSource(canEdit, {
                                onStart: () => setDragged(card.id),
                                onEnd: () => {
                                  setDragged(null);
                                  setDropHint(null);
                                  setHoverCell(null);
                                },
                              })}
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
                                <ChecklistBadge card={card} />
                                <Box sx={{ flexGrow: 1 }} />
                                {card.assignedUserName && (
                                  <UserAvatar name={card.assignedUserName} imageUrl={card.assignedUserImageUrl} size={22} />
                                )}
                                {/* Phone only. The negative margin keeps its 44px target from
                                    growing the card's fixed top row. */}
                                <CardMenuButton
                                  card={card}
                                  onOpen={canEdit ? openCardMenu : undefined}
                                  sx={{ my: -1.25, mr: -0.75 }}
                                />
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
                                    label={card.epicTitle}
                                    sx={{
                                      maxWidth: 120,
                                      borderColor: card.epicColor ?? undefined,
                                      color: card.epicColor ?? undefined,
                                    }}
                                    clickable
                                    onClick={(e) => {
                                      e.stopPropagation();
                                      navigate(`/projects/${card.projectId}/containers/${card.epicId}`);
                                    }}
                                  />
                                )}
                                {card.storyPoints != null && (
                                  <Chip size="small" variant="outlined" label={`${card.storyPoints}`} title={t("board.storyPoints")} />
                                )}
                                {card.commentCount > 0 && (
                                  <Typography
                                    variant="caption"
                                    sx={{
                                      color: "text.secondary",
                                      whiteSpace: "nowrap"
                                    }}>
                                    <ChatBubbleOutlinedIcon sx={{ fontSize: "inherit", verticalAlign: "-0.15em", mr: 0.25 }} />
                                        {card.commentCount}
                                  </Typography>
                                )}
                              </Stack>
                            </Paper>
                            </Fragment>
                          ))}

                          {dragged != null && dropHint?.key === key && dropHint.before === null && (
                            <DropSlot height={CARD_HEIGHT} onDropHere={() => onDropInCell(col.id, lane)} />
                          )}

                          {canEdit ? (
                            <Button
                              size="small"
                              fullWidth
                              startIcon={<AddIcon />}
                              sx={{ justifyContent: "flex-start" }}
                              onClick={() => setQuickAdd(cellDestination(col.id, lane, col.name))}
                            >
                              {t("board.addCard")}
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
              width: isPhone ? "auto" : 260,
              flexShrink: 0,
              p: 1.5,
              bgcolor: "board.bucket",
              maxHeight: { md: "calc(100vh - 180px)" },
              overflowY: "auto",
            }}
          >
            <Typography sx={{
              fontWeight: 600
            }}>{t("board.offBoard.title")}</Typography>
            <Typography
              variant="caption"
              sx={{
                color: "text.secondary",
                display: "block",
                mb: 1
              }}>
              {t("board.offBoard.hint")}
            </Typography>
            <Stack spacing={0.75}>
              {orphans.map((card) => (
                <Paper
                  key={card.id}
                  {...dragSource(canEdit, { onStart: () => setDragged(card.id), onEnd: () => setDragged(null) })}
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
                    <CardMenuButton card={card} onOpen={canEdit ? openCardMenu : undefined} sx={{ ml: "auto", my: -1 }} />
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

      <QuickAddDialog
        projectId={projectId}
        projectType={project?.type ?? ProjectType.Kanban}
        usesSprints={features.sprints}
        destination={quickAdd ?? BACKLOG}
        open={quickAdd !== null}
        onClose={() => setQuickAdd(null)}
        onOpenCard={(c) => {
          setQuickAdd(null);
          setSelected(c);
        }}
      />

      <ResponsiveCardEditor
        card={selected}
        onClose={() => setSelected(null)}
        readOnly={!canEdit}
      />

      {/* Right-click flag/blocked menu for board cards */}
      {cardMenu}

      {/* Add column dialog */}
      <ResponsiveDialog open={colDialog} onClose={() => setColDialog(false)} fullWidth maxWidth="xs">
        <DialogTitle>{t("board.addColumn.title")}</DialogTitle>
        <DialogContent>
          <TextField
            autoFocus
            fullWidth
            label={t("board.addColumn.name")}
            value={newName}
            onChange={(e) => setNewName(e.target.value)}
            sx={{ mt: 1 }}
          />
          <TextField
            fullWidth
            label={t("board.addColumn.state")}
            value={newColState}
            onChange={(e) => setNewColState(e.target.value)}
            placeholder={newName.trim() || t("board.addColumn.statePlaceholder")}
            helperText={t("board.addColumn.stateHelp")}
            sx={{ mt: 2 }}
          />
          <TextField
            fullWidth
            type="number"
            label={t("board.addColumn.wip")}
            value={newColWip}
            onChange={(e) => setNewColWip(e.target.value)}
            placeholder={t("board.addColumn.wipPlaceholder")}
            slotProps={{ htmlInput: { min: 1 } }}
            helperText={t("board.addColumn.wipHelp")}
            sx={{ mt: 2 }}
          />
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setColDialog(false)}>{t("common.cancel")}</Button>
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
            {t("common.add")}
          </Button>
        </DialogActions>
      </ResponsiveDialog>

      {/* WIP-limit dialog: view/set/clear a column's limit. */}
      {wipCol && (
        <WipLimitDialog key={wipCol.id} column={wipCol} hardWip={features.hardWip} onClose={() => setWipCol(null)} onError={(e) => setError(apiErrorMessage(e))} />
      )}

      {/* Add swimlane dialog */}
      <ResponsiveDialog open={laneDialog} onClose={() => setLaneDialog(false)} fullWidth maxWidth="xs">
        <DialogTitle>{t("board.addSwimlane.title")}</DialogTitle>
        <DialogContent>
          <TextField
            autoFocus
            fullWidth
            label={t("board.addSwimlane.name")}
            value={newName}
            onChange={(e) => setNewName(e.target.value)}
            sx={{ mt: 1 }}
          />
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setLaneDialog(false)}>{t("common.cancel")}</Button>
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
            {t("common.add")}
          </Button>
        </DialogActions>
      </ResponsiveDialog>
    </Box>
  );
}
