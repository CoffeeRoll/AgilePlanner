import { useEffect, useMemo, useState } from "react";
import { Link as RouterLink, useParams } from "react-router-dom";
import { Alert, Box, Button, Chip, IconButton, Link, Paper, Stack, Tooltip, Typography } from "@mui/material";
import ChevronRightIcon from "@mui/icons-material/ChevronRight";
import ExpandMoreIcon from "@mui/icons-material/ExpandMore";
import ListAltIcon from "@mui/icons-material/ListAlt";
import UnfoldLessIcon from "@mui/icons-material/UnfoldLess";
import UnfoldMoreIcon from "@mui/icons-material/UnfoldMore";
import {
  useGetProjectCardsQuery,
  useGetProjectQuery,
  useScheduleCardMutation,
} from "../store/api";
import { CardType, ProjectRole, type CardDto } from "../types";
import { cardRef } from "../labels";
import { projectFeatures } from "../features";
import { canEditProject } from "../permissions";
import CardEditorDialog from "../components/CardEditorDialog";

const DAY_W = 28; // px per day
const ROW_H = 40;
const LABEL_W = 260;
const HEADER_H = 44;
const MS_DAY = 86_400_000;

/** Local midnight of an ISO date's calendar day (ignores the time/zone part). */
const parseDay = (iso: string): Date => new Date(`${iso.slice(0, 10)}T00:00:00`);
const startOfDay = (d: Date): Date => new Date(d.getFullYear(), d.getMonth(), d.getDate());
const addDays = (d: Date, n: number): Date => new Date(d.getFullYear(), d.getMonth(), d.getDate() + n);
const daysBetween = (a: Date, b: Date): number => Math.round((startOfDay(b).getTime() - startOfDay(a).getTime()) / MS_DAY);
/** Serialize a calendar day as UTC midnight so it round-trips identically everywhere. */
const toIso = (d: Date): string => new Date(Date.UTC(d.getFullYear(), d.getMonth(), d.getDate())).toISOString();

type Row =
  | {
      kind: "card";
      card: CardDto;
      depth: number;
      collapsible?: boolean;
      collapsed?: boolean;
      /** For tasks under an epic: the parent epic's color, shown as a left stripe. */
      epicColor?: string;
      /** For epics: completed vs total child tasks, drives the bar's progress fill. */
      progress?: { done: number; total: number };
    }
  | { kind: "header"; label: string };

interface DragState {
  id: number;
  mode: "move" | "start" | "due";
  originX: number;
  start: Date;
  due: Date;
  delta: number; // whole days
  moved: boolean;
}

/**
 * Interactive Gantt-style timeline: epics and their tasks as draggable bars. Drag a bar to
 * move it (duration preserved), drag its edges to change the start/due date, click to open.
 * Saves go through the narrow schedule endpoint so nothing else on the card is touched.
 */
export default function GanttPage() {
  const projectId = Number(useParams().projectId);
  const { data: project } = useGetProjectQuery(projectId);
  const { data: cards = [] } = useGetProjectCardsQuery(projectId);
  const [scheduleCard] = useScheduleCardMutation();

  const canEdit = canEditProject(project);
  const features = projectFeatures(project);

  const [selected, setSelected] = useState<CardDto | null>(null);
  const [drag, setDrag] = useState<DragState | null>(null);
  const [collapsedEpics, setCollapsedEpics] = useState<Set<number>>(new Set());
  const [error, setError] = useState<string | null>(null);

  const fail = (e: unknown) => setError(e instanceof Error ? e.message : "Something went wrong.");

  const toggleEpic = (id: number) =>
    setCollapsedEpics((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });

  // Epics that actually have tasks under them (the only ones the collapse toggle affects).
  const collapsibleEpicIds = useMemo(() => {
    const withTasks = new Set(
      cards.filter((c) => c.type !== CardType.Epic && c.epicId != null).map((c) => c.epicId as number),
    );
    return cards.filter((c) => c.type === CardType.Epic && withTasks.has(c.id)).map((c) => c.id);
  }, [cards]);
  const allCollapsed =
    collapsibleEpicIds.length > 0 && collapsibleEpicIds.every((id) => collapsedEpics.has(id));

  // Epics with their tasks beneath them (hidden when the epic is collapsed), then tasks
  // outside any epic.
  const rows = useMemo<Row[]>(() => {
    const epics = cards.filter((c) => c.type === CardType.Epic);
    const tasks = cards.filter((c) => c.type !== CardType.Epic);
    const result: Row[] = [];
    for (const epic of epics) {
      const children = tasks.filter((t) => t.epicId === epic.id);
      const collapsed = collapsedEpics.has(epic.id);
      const done = children.filter((t) => t.completedAt != null).length;
      result.push({
        kind: "card",
        card: epic,
        depth: 0,
        collapsible: children.length > 0,
        collapsed,
        progress: { done, total: children.length },
      });
      if (!collapsed) {
        // Match the epic bar's color resolution so the stripe reads as "this epic".
        const stripe = epic.color ?? "#7E57C2";
        for (const t of children) result.push({ kind: "card", card: t, depth: 1, epicColor: stripe });
      }
    }
    const loose = tasks.filter((t) => t.epicId == null);
    if (loose.length > 0) {
      if (epics.length > 0) result.push({ kind: "header", label: "Not in an epic" });
      for (const t of loose) result.push({ kind: "card", card: t, depth: 0 });
    }
    return result;
  }, [cards, collapsedEpics]);

  // The bar for a card: missing one date → single-day bar on the other; the in-flight drag
  // is applied live so the bar follows the cursor in whole-day steps.
  const barOf = (c: CardDto): { start: Date; due: Date } | null => {
    let start = c.startDate ? parseDay(c.startDate) : null;
    let due = c.dueDate ? parseDay(c.dueDate) : null;
    if (!start && !due) return null;
    start ??= due!;
    due ??= start;
    if (drag && drag.id === c.id) {
      if (drag.mode === "move") return { start: addDays(drag.start, drag.delta), due: addDays(drag.due, drag.delta) };
      if (drag.mode === "start") {
        const s = addDays(drag.start, drag.delta);
        return { start: s > drag.due ? drag.due : s, due: drag.due };
      }
      const d = addDays(drag.due, drag.delta);
      return { start: drag.start, due: d < drag.start ? drag.start : d };
    }
    return { start, due };
  };

  // Chart range: a window around today, stretched to include every scheduled bar.
  const today = startOfDay(new Date());
  const { chartStart, totalDays } = useMemo(() => {
    let min = addDays(today, -7);
    let max = addDays(today, 42);
    for (const c of cards) {
      if (c.startDate) {
        const s = parseDay(c.startDate);
        if (s < min) min = addDays(s, -3);
      }
      if (c.dueDate) {
        const d = parseDay(c.dueDate);
        if (d > max) max = addDays(d, 7);
      }
    }
    return { chartStart: min, totalDays: Math.min(daysBetween(min, max) + 1, 500) };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cards]);

  // Month bands + weekend shading for the header/background.
  const months = useMemo(() => {
    const bands: { label: string; days: number }[] = [];
    for (let i = 0; i < totalDays; i++) {
      const d = addDays(chartStart, i);
      const label = d.toLocaleDateString(undefined, { month: "short", year: "numeric" });
      if (bands.length > 0 && bands[bands.length - 1].label === label) bands[bands.length - 1].days++;
      else bands.push({ label, days: 1 });
    }
    return bands;
  }, [chartStart, totalDays]);

  const weekends = useMemo(() => {
    const idx: number[] = [];
    for (let i = 0; i < totalDays; i++) {
      const day = addDays(chartStart, i).getDay();
      if (day === 0 || day === 6) idx.push(i);
    }
    return idx;
  }, [chartStart, totalDays]);

  const beginDrag = (e: React.PointerEvent, c: CardDto, mode: DragState["mode"]) => {
    const bar = barOf(c);
    if (!bar) return;
    e.preventDefault();
    setDrag({ id: c.id, mode, originX: e.clientX, start: bar.start, due: bar.due, delta: 0, moved: false });
  };

  useEffect(() => {
    if (!drag) return;
    const onMove = (e: PointerEvent) => {
      const delta = Math.round((e.clientX - drag.originX) / DAY_W);
      const moved = drag.moved || Math.abs(e.clientX - drag.originX) > 4;
      if (delta !== drag.delta || moved !== drag.moved) setDrag({ ...drag, delta, moved });
    };
    const onUp = () => {
      const card = cards.find((c) => c.id === drag.id);
      setDrag(null);
      if (!card) return;
      if (!drag.moved) {
        setSelected(card); // a plain click opens the editor
        return;
      }
      const bar = barOf(card);
      if (!bar) return;
      scheduleCard({ id: card.id, body: { startDate: toIso(bar.start), dueDate: toIso(bar.due) } })
        .unwrap()
        .catch(fail);
    };
    window.addEventListener("pointermove", onMove);
    window.addEventListener("pointerup", onUp);
    return () => {
      window.removeEventListener("pointermove", onMove);
      window.removeEventListener("pointerup", onUp);
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [drag, cards]);

  // Put an unscheduled item on the timeline with a sensible default window.
  const scheduleDefault = (c: CardDto) => {
    const span = c.type === CardType.Epic ? 13 : 2;
    scheduleCard({ id: c.id, body: { startDate: toIso(today), dueDate: toIso(addDays(today, span)) } })
      .unwrap()
      .catch(fail);
  };

  if (!project) return <Typography color="text.secondary">Loading…</Typography>;

  if (!features.gantt) {
    return (
      <Alert severity="info">
        The timeline is disabled for this project.
        {project.myRole === ProjectRole.Admin ? (
          <>
            {" "}
            Enable it under{" "}
            <Link component={RouterLink} to={`/projects/${projectId}/settings`}>
              Settings → Features
            </Link>
            .
          </>
        ) : (
          " A project admin can enable it in the project settings."
        )}
      </Alert>
    );
  }

  const chartW = totalDays * DAY_W;
  const todayX = daysBetween(chartStart, today) * DAY_W;

  return (
    <Box>
      <Stack direction="row" justifyContent="space-between" alignItems="center" mb={1} flexWrap="wrap" gap={1}>
        <Typography variant="h4">Timeline</Typography>
        <Stack direction="row" spacing={1} alignItems="center">
          {collapsibleEpicIds.length > 0 && (
            <Tooltip title={allCollapsed ? "Expand all epics" : "Collapse all epics"}>
              <IconButton
                size="small"
                onClick={() => setCollapsedEpics(allCollapsed ? new Set() : new Set(collapsibleEpicIds))}
                aria-label={allCollapsed ? "Expand all epics" : "Collapse all epics"}
              >
                {allCollapsed ? <UnfoldMoreIcon fontSize="small" /> : <UnfoldLessIcon fontSize="small" />}
              </IconButton>
            </Tooltip>
          )}
          <Button startIcon={<ListAltIcon />} component={RouterLink} to={`/projects/${projectId}`}>
            Plan work
          </Button>
        </Stack>
      </Stack>
      <Typography variant="body2" color="text.secondary" mb={2}>
        Gantt-style planning: drag a bar to move it, drag its edges to change the start or due date,
        click it to open the item.
      </Typography>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {rows.length === 0 ? (
        <Typography color="text.secondary">Nothing to plan yet — create epics and tasks first.</Typography>
      ) : (
        <Paper variant="outlined" sx={{ overflow: "auto", maxHeight: "calc(100vh - 240px)" }}>
          <Box sx={{ minWidth: LABEL_W + chartW, position: "relative" }}>
            {/* Header: month bands + day numbers; sticky while scrolling down. */}
            <Box sx={{ display: "flex", position: "sticky", top: 0, zIndex: 3, bgcolor: "background.paper", borderBottom: 2, borderColor: "divider", height: HEADER_H }}>
              <Box sx={{ width: LABEL_W, flexShrink: 0, position: "sticky", left: 0, zIndex: 4, bgcolor: "background.paper", borderRight: 1, borderColor: "divider" }} />
              <Box sx={{ width: chartW, flexShrink: 0 }}>
                <Box sx={{ display: "flex", height: 20 }}>
                  {months.map((m, i) => (
                    <Typography key={i} variant="caption" fontWeight={600} sx={{ width: m.days * DAY_W, flexShrink: 0, pl: 0.5, borderLeft: i > 0 ? 1 : 0, borderColor: "divider", whiteSpace: "nowrap", overflow: "hidden" }}>
                      {m.label}
                    </Typography>
                  ))}
                </Box>
                <Box sx={{ display: "flex", height: HEADER_H - 20 }}>
                  {Array.from({ length: totalDays }, (_, i) => (
                    <Typography key={i} variant="caption" color="text.secondary" sx={{ width: DAY_W, flexShrink: 0, textAlign: "center", fontSize: 10 }}>
                      {addDays(chartStart, i).getDate()}
                    </Typography>
                  ))}
                </Box>
              </Box>
            </Box>

            {/* Rows */}
            {rows.map((row, ri) =>
              row.kind === "header" ? (
                <Box key={`h-${ri}`} sx={{ display: "flex", height: 28, borderTop: 1, borderColor: "divider" }}>
                  <Box sx={{ width: LABEL_W, flexShrink: 0, position: "sticky", left: 0, zIndex: 2, bgcolor: "board.cell", px: 1.5, display: "flex", alignItems: "center", borderRight: 1, borderColor: "divider" }}>
                    <Typography variant="caption" fontWeight={600} color="text.secondary">
                      {row.label}
                    </Typography>
                  </Box>
                  <Box sx={{ width: chartW, flexShrink: 0, bgcolor: "board.cell" }} />
                </Box>
              ) : (
                <GanttRow
                  key={row.card.id}
                  card={row.card}
                  depth={row.depth}
                  bar={barOf(row.card)}
                  chartStart={chartStart}
                  chartW={chartW}
                  weekends={weekends}
                  todayX={todayX}
                  canEdit={canEdit}
                  dragging={drag?.id === row.card.id}
                  collapsible={row.collapsible}
                  collapsed={row.collapsed}
                  epicColor={row.epicColor}
                  progress={row.progress}
                  onToggleCollapse={() => toggleEpic(row.card.id)}
                  onBeginDrag={beginDrag}
                  onOpen={() => setSelected(row.card)}
                  onScheduleDefault={() => scheduleDefault(row.card)}
                />
              ),
            )}
          </Box>
        </Paper>
      )}

      <CardEditorDialog
        card={selected}
        readOnly={!canEdit}
        onClose={() => setSelected(null)}
      />
    </Box>
  );
}

interface GanttRowProps {
  card: CardDto;
  depth: number;
  bar: { start: Date; due: Date } | null;
  chartStart: Date;
  chartW: number;
  weekends: number[];
  todayX: number;
  canEdit: boolean;
  dragging: boolean;
  collapsible?: boolean;
  collapsed?: boolean;
  epicColor?: string;
  progress?: { done: number; total: number };
  onToggleCollapse?: () => void;
  onBeginDrag: (e: React.PointerEvent, c: CardDto, mode: "move" | "start" | "due") => void;
  onOpen: () => void;
  onScheduleDefault: () => void;
}

function GanttRow({ card, depth, bar, chartStart, chartW, weekends, todayX, canEdit, dragging, collapsible, collapsed, epicColor, progress, onToggleCollapse, onBeginDrag, onOpen, onScheduleDefault }: GanttRowProps) {
  const isEpic = card.type === CardType.Epic;
  const closed = card.state === "Closed";
  const barColor = closed ? "#66996b" : isEpic ? card.color ?? "#7E57C2" : "#1b6ec2";
  const progressPct = progress && progress.total > 0 ? Math.round((progress.done / progress.total) * 100) : null;

  const x = bar ? daysBetween(chartStart, bar.start) * DAY_W : 0;
  const w = bar ? (daysBetween(bar.start, bar.due) + 1) * DAY_W - 4 : 0;

  const dateLabel = bar
    ? `${bar.start.toLocaleDateString(undefined, { month: "short", day: "numeric" })} – ${bar.due.toLocaleDateString(undefined, { month: "short", day: "numeric" })}`
    : "Unscheduled";

  return (
    <Box sx={{ display: "flex", height: ROW_H, borderTop: 1, borderColor: "divider" }}>
      {/* Sticky label column */}
      <Box
        sx={{
          width: LABEL_W,
          flexShrink: 0,
          position: "sticky",
          left: 0,
          zIndex: 2,
          bgcolor: "background.paper",
          borderRight: 1,
          borderColor: "divider",
          display: "flex",
          alignItems: "center",
          gap: 0.75,
          pl: 1.5 + depth * 2.5,
          pr: 1,
          cursor: "pointer",
          "&:hover": { bgcolor: "board.bucket" },
        }}
        onClick={onOpen}
      >
        {/* Left stripe grouping a task under its epic (matches the epic's color). */}
        {depth > 0 && epicColor && (
          <Box sx={{ position: "absolute", left: 0, top: 0, bottom: 0, width: 4, bgcolor: epicColor }} />
        )}
        {isEpic && (
          <IconButton
            size="small"
            sx={{ p: 0, flexShrink: 0, visibility: collapsible ? "visible" : "hidden" }}
            onClick={(e) => {
              e.stopPropagation();
              onToggleCollapse?.();
            }}
            aria-label={collapsed ? "Expand epic" : "Collapse epic"}
          >
            {collapsed ? <ChevronRightIcon fontSize="small" /> : <ExpandMoreIcon fontSize="small" />}
          </IconButton>
        )}
        {isEpic && (
          <Chip
            size="small"
            label={cardRef(card)}
            sx={{ bgcolor: card.color ?? undefined, color: card.color ? "#fff" : undefined, flexShrink: 0 }}
          />
        )}
        <Box sx={{ minWidth: 0 }}>
          <Typography variant="body2" fontWeight={isEpic ? 600 : 400} noWrap>
            {card.title}
          </Typography>
          <Typography variant="caption" color="text.secondary" noWrap display="block" sx={{ lineHeight: 1 }}>
            {dateLabel}
            {isEpic && progress && progress.total > 0 ? ` · ${progress.done}/${progress.total} done` : ""}
          </Typography>
        </Box>
      </Box>

      {/* Timeline cell */}
      <Box sx={{ width: chartW, flexShrink: 0, position: "relative" }}>
        {weekends.map((i) => (
          <Box key={i} sx={{ position: "absolute", left: i * DAY_W, width: DAY_W, top: 0, bottom: 0, bgcolor: "board.bucket" }} />
        ))}
        <Box sx={{ position: "absolute", left: todayX, width: 0, top: 0, bottom: 0, borderLeft: (t) => `2px solid ${t.palette.error.main}`, opacity: 0.6 }} />

        {bar ? (
          <Box
            onPointerDown={(e) => (canEdit ? onBeginDrag(e, card, "move") : onOpen())}
            sx={{
              position: "absolute",
              left: x + 2,
              width: Math.max(w, DAY_W - 4),
              top: 7,
              height: ROW_H - 14,
              borderRadius: 1,
              bgcolor: barColor,
              opacity: dragging ? 0.75 : closed ? 0.65 : 1,
              boxShadow: dragging ? 4 : 1,
              color: "#fff",
              display: "flex",
              alignItems: "center",
              px: 1,
              fontSize: 12,
              whiteSpace: "nowrap",
              overflow: "hidden",
              cursor: canEdit ? "grab" : "pointer",
              userSelect: "none",
              touchAction: "none",
              zIndex: 1,
            }}
          >
            {/* Progress fill: how much of the epic's child tasks are complete. */}
            {isEpic && progressPct != null && (
              <Box
                sx={{
                  position: "absolute",
                  left: 0,
                  top: 0,
                  bottom: 0,
                  width: `${progressPct}%`,
                  bgcolor: "rgba(0, 0, 0, 0.28)",
                  pointerEvents: "none",
                }}
              />
            )}
            <Box
              component="span"
              sx={{ position: "relative", zIndex: 1, overflow: "hidden", textOverflow: "ellipsis", pointerEvents: "none" }}
            >
              {card.title}
              {isEpic && progressPct != null ? ` · ${progressPct}%` : ""}
            </Box>
            {canEdit && (
              <>
                <Box
                  onPointerDown={(e) => {
                    e.stopPropagation();
                    onBeginDrag(e, card, "start");
                  }}
                  sx={{ position: "absolute", left: 0, top: 0, bottom: 0, width: 8, cursor: "ew-resize" }}
                />
                <Box
                  onPointerDown={(e) => {
                    e.stopPropagation();
                    onBeginDrag(e, card, "due");
                  }}
                  sx={{ position: "absolute", right: 0, top: 0, bottom: 0, width: 8, cursor: "ew-resize" }}
                />
              </>
            )}
          </Box>
        ) : (
          canEdit && (
            <Button
              size="small"
              variant="text"
              onClick={onScheduleDefault}
              sx={{ position: "absolute", left: todayX + 6, top: 5, textTransform: "none", fontSize: 12 }}
            >
              + Schedule
            </Button>
          )
        )}
      </Box>
    </Box>
  );
}
