import { useEffect, useMemo, useState, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Alert, Box, Button, Chip, IconButton, Paper, Stack, ToggleButton, ToggleButtonGroup, Tooltip, Typography } from "@mui/material";
import ChevronRightIcon from "@mui/icons-material/ChevronRight";
import ExpandMoreIcon from "@mui/icons-material/ExpandMore";
import { useGetCardLevelsQuery, useScheduleCardMutation } from "../../store/api";
import { levelPlural } from "../../labels";
import { CardType } from "../../types";
import Expandable from "../Expandable";
import { addDays, daysBetween, fmtDay, parseDay, startOfDay, toIso } from "./dates";
import { depthSteps, isOverdue as isItemOverdue, outline, type DaySpan } from "./model";
import { readJsonPref, writeJsonPref } from "../../storage";
import { formatDate } from "../../format";
import { apiErrorMessage } from "../../apiError";
import { cardColor, readableText } from "../../cardColors";

const DAY_W = 24; // px per day
const ROW_H = 40;
const LANE_H = 36; // milestone lane (and each per-project sub-lane)
const LABEL_W = 280;
const HEADER_H = 44;
const DIAMOND = 16;

/** One plannable item on the timeline, normalized across project and program modes. */
export interface TimelineItem {
  id: number;
  /** "APOL-1"-style reference. */
  refLabel: string;
  title: string;
  type: CardType;
  /** The card's own color; null means its type's. */
  color?: string | null;
  /** The type's color, as the server sends it. Bars and markers have no default of their own. */
  typeColor: string;
  startDate?: string | null;
  dueDate?: string | null;
  /** Completed vs total tasks; drives the bar's progress fill when total > 0. */
  progress?: { done: number; total: number };
  closed?: boolean;
  /** The rank of the level its type sits on: 0 for work, higher for a container, null for a marker. */
  level?: number | null;
  /** How deep in its group's tree the row sits: 1 under the group's container, 2 under one of its
   * containers, and so on. */
  depth?: number;
  /** For a container: the days the open cards under it fall on, at any depth. Unset when none is
   * dated. */
  rollUp?: DaySpan | null;
}

export interface TimelineGroup {
  item: TimelineItem;
  children: TimelineItem[];
}

/** A per-project milestone row under the main lane (program mode). */
export interface MilestoneSubLane {
  key: string;
  label: string;
  items: TimelineItem[];
}

/** A container's row: bold, and a bar sized for one when first scheduled. */
const isContainer = (it: TimelineItem) => (it.level ?? 0) > 0;
// A status, not a type: anything closed shows as done, whatever its color.
const DONE_COLOR = "#66996b";

interface DragState {
  id: number;
  mode: "move" | "start" | "due";
  originX: number;
  start: Date;
  due: Date;
  delta: number; // whole days
  moved: boolean;
}

interface TimelineChartProps {
  /** Top-level bars (epics / Program Epics), each with the rows nested under it. */
  groups: TimelineGroup[];
  /** Items outside any group, rendered under a section header. */
  loose: TimelineItem[];
  looseLabel: string;
  /** Rendered on the always-visible milestone lane under the date header. */
  milestones: TimelineItem[];
  /** Expandable per-project milestone rows under the main lane (program mode). Collapsed
   * until the user expands them. */
  milestoneSubLanes?: MilestoneSubLane[];
  emptyText: string;
  canEdit: boolean;
  /** Collapse every group on first load (program timelines start collapsed). */
  defaultCollapsed?: boolean;
  /** The preference key that remembers which containers are collapsed. Unset: nothing is kept. */
  rememberAs?: string;
  onOpen: (item: TimelineItem) => void;
  /** Extra label-cell actions on a group row (e.g. the program bulk-assign button). */
  groupAction?: (item: TimelineItem) => ReactNode;
}

/**
 * The shared Gantt-style timeline editor behind both the project and program timelines:
 * month/day header, an always-visible milestone lane (expandable to per-project rows in
 * program mode), collapsible groups with a color stripe marking children, drag to
 * move/resize, click to open, "+ Schedule" for unscheduled items, and behind-schedule
 * highlighting (past due and not complete). Saves go through the narrow schedule endpoint
 * so nothing else on the card is touched.
 */
export default function TimelineChart({ groups, loose, looseLabel, milestones, milestoneSubLanes = [], emptyText, canEdit, defaultCollapsed = false, rememberAs, onOpen, groupAction }: TimelineChartProps) {
  const [scheduleCard] = useScheduleCardMutation();
  const { data: levels = [] } = useGetCardLevelsQuery();
  const { t } = useTranslation();
  const [drag, setDrag] = useState<DragState | null>(null);
  // Which containers are collapsed: as this reader left them, when remembered. The stored value
  // is whatever JSON was there, so only an array of numbers is taken.
  const [remembered] = useState(() => {
    const raw = rememberAs ? readJsonPref<unknown>(rememberAs, null) : null;
    return Array.isArray(raw) ? new Set(raw.filter((id): id is number => typeof id === "number")) : null;
  });
  const [collapsed, setCollapsed] = useState<Set<number>>(remembered ?? new Set());
  const [collapseInitialized, setCollapseInitialized] = useState(remembered != null || !defaultCollapsed);
  useEffect(() => {
    if (rememberAs && collapseInitialized) writeJsonPref(rememberAs, [...collapsed]);
  }, [rememberAs, collapsed, collapseInitialized]);
  const [laneExpanded, setLaneExpanded] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const fail = (e: unknown) => setError(apiErrorMessage(e, t("timeline.chart.rescheduleFailed")));

  const items = useMemo(() => {
    const all = new Map<number, TimelineItem>();
    for (const g of groups) {
      all.set(g.item.id, g.item);
      for (const c of g.children) all.set(c.id, c);
    }
    for (const it of loose) all.set(it.id, it);
    for (const m of milestones) all.set(m.id, m);
    for (const lane of milestoneSubLanes) for (const m of lane.items) all.set(m.id, m);
    return all;
  }, [groups, loose, milestones, milestoneSubLanes]);

  // Every container with rows under it: the groups' own, and the ones nested in them.
  const collapsibleIds = useMemo(
    () =>
      groups.flatMap((g) => [
        ...(g.children.length > 0 ? [g.item.id] : []),
        ...outline(g.children, new Set()).filter((r) => r.hasChildren).map((r) => r.item.id),
      ]),
    [groups],
  );
  // The depth control: the top containers alone, one level more at each step, then everything.
  const steps = useMemo(
    () => depthSteps(collapsibleIds.map((id) => ({ id, level: items.get(id)?.level }))),
    [collapsibleIds, items],
  );
  const currentStep = steps.find(
    (s) => collapsibleIds.every((id) => s.collapsed.has(id) === collapsed.has(id)),
  );
  const stepLabel = (rank: number, first: boolean) => {
    const level = levels.find((l) => l.rank === rank);
    const name = level ? levelPlural(level) : String(rank);
    return first ? name : t("timeline.chart.depthMore", { level: name });
  };
  const toggleGroup = (id: number) =>
    setCollapsed((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });

  // Start-collapsed mode: once the groups first arrive, collapse them all (later additions
  // stay expanded so a just-created group is visible).
  if (!collapseInitialized && groups.length > 0) {
    setCollapsed(new Set(groups.filter((g) => g.children.length > 0).map((g) => g.item.id)));
    setCollapseInitialized(true);
  }

  // The bar for an item: missing one date -> single-day bar on the other; the in-flight drag
  // is applied live so the bar follows the cursor in whole-day steps.
  const barOf = (it: TimelineItem): { start: Date; due: Date } | null => {
    let start = it.startDate ? parseDay(it.startDate) : null;
    let due = it.dueDate ? parseDay(it.dueDate) : null;
    if (!start && !due) return null;
    start ??= due!;
    due ??= start;
    if (drag && drag.id === it.id) {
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

  const today = startOfDay(new Date());
  const isOverdue = (it: TimelineItem): boolean => isItemOverdue(it, today);

  // Chart range: a window around today, stretched to include every scheduled item.
  const { chartStart, totalDays } = useMemo(() => {
    let min = addDays(today, -7);
    let max = addDays(today, 49);
    for (const it of items.values()) {
      if (it.rollUp) {
        const s = parseDay(it.rollUp.start);
        const d = parseDay(it.rollUp.due);
        if (s < min) min = addDays(s, -7);
        if (d > max) max = addDays(d, 14);
      }
      if (it.startDate) {
        const s = parseDay(it.startDate);
        if (s < min) min = addDays(s, -7);
      }
      if (it.dueDate) {
        const d = parseDay(it.dueDate);
        if (d > max) max = addDays(d, 14);
      }
    }
    return { chartStart: min, totalDays: Math.min(daysBetween(min, max) + 1, 800) };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [items]);

  const months = useMemo(() => {
    const bands: { label: string; days: number }[] = [];
    for (let i = 0; i < totalDays; i++) {
      const label = formatDate(addDays(chartStart, i), "monthYear");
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

  const beginDrag = (e: React.PointerEvent, it: TimelineItem, mode: DragState["mode"]) => {
    const bar = barOf(it);
    if (!bar) return;
    e.preventDefault();
    setDrag({ id: it.id, mode, originX: e.clientX, start: bar.start, due: bar.due, delta: 0, moved: false });
  };

  useEffect(() => {
    if (!drag) return;
    const onMove = (e: PointerEvent) => {
      const delta = Math.round((e.clientX - drag.originX) / DAY_W);
      const moved = drag.moved || Math.abs(e.clientX - drag.originX) > 4;
      if (delta !== drag.delta || moved !== drag.moved) setDrag({ ...drag, delta, moved });
    };
    const onUp = () => {
      const it = items.get(drag.id);
      setDrag(null);
      if (!it) return;
      if (!drag.moved) {
        onOpen(it); // a plain click opens the editor
        return;
      }
      const bar = barOf(it);
      if (!bar) return;
      scheduleCard({ id: it.id, body: { startDate: toIso(bar.start), dueDate: toIso(bar.due) } })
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
  }, [drag, items]);

  // Give a container the dates its work falls on: one schedule call, the container alone.
  const fitToWork = (it: TimelineItem) => {
    if (!it.rollUp) return;
    scheduleCard({ id: it.id, body: { startDate: toIso(parseDay(it.rollUp.start)), dueDate: toIso(parseDay(it.rollUp.due)) } })
      .unwrap()
      .catch(fail);
  };

  // Put an unscheduled item on the timeline with a sensible default window.
  const scheduleDefault = (it: TimelineItem) => {
    // A default window that grows with the level: days for work, weeks for a container, a month
    // and more for the levels above.
    const span = it.level == null || it.level <= 0 ? 2 : it.level === 1 ? 6 : it.level === 2 ? 13 : 27;
    scheduleCard({ id: it.id, body: { startDate: toIso(today), dueDate: toIso(addDays(today, span)) } })
      .unwrap()
      .catch(fail);
  };

  if (groups.length === 0 && loose.length === 0 && milestones.length === 0 && milestoneSubLanes.every((l) => l.items.length === 0)) {
    return (
      <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
        <Typography sx={{
          color: "text.secondary"
        }}>{emptyText}</Typography>
      </Paper>
    );
  }

  const chartW = totalDays * DAY_W;
  const todayX = daysBetween(chartStart, today) * DAY_W;
  const showLane = milestones.length > 0 || milestoneSubLanes.length > 0;
  // Collapsed, the main lane shows EVERY milestone (own + children's); expanding moves each
  // child milestone down into its project's row, leaving only the program's own up top.
  const mainLaneItems = laneExpanded ? milestones : [...milestones, ...milestoneSubLanes.flatMap((l) => l.items)];

  // Same-day milestones cascade a few px right so every diamond stays clickable.
  const laneOffsetsOf = (list: TimelineItem[]): Map<number, number> => {
    const offsets = new Map<number, number>();
    const seen = new Map<number, number>();
    for (const m of list) {
      if (!m.startDate && !m.dueDate) continue;
      const day = daysBetween(chartStart, parseDay((m.startDate ?? m.dueDate)!));
      const k = seen.get(day) ?? 0;
      seen.set(day, k + 1);
      offsets.set(m.id, k);
    }
    return offsets;
  };

  const renderLaneChart = (list: TimelineItem[]) => {
    const offsets = laneOffsetsOf(list);
    return (
      <Box sx={{ width: chartW, flexShrink: 0, position: "relative" }}>
        {weekends.map((i) => (
          <Box key={i} sx={{ position: "absolute", left: i * DAY_W, width: DAY_W, top: 0, bottom: 0, bgcolor: "board.bucket" }} />
        ))}
        <Box sx={{ position: "absolute", left: todayX, width: 0, top: 0, bottom: 0, borderLeft: (theme) => `2px solid ${theme.palette.error.main}`, opacity: 0.6 }} />
        {list.map((m) => {
          const bar = barOf(m);
          if (!bar) return null;
          const overdue = isOverdue(m);
          const x = daysBetween(chartStart, bar.start) * DAY_W + (DAY_W - DIAMOND) / 2 + (offsets.get(m.id) ?? 0) * 7;
          return (
            <Tooltip key={m.id} title={`${m.refLabel} · ${m.title} · ${fmtDay(bar.start)}${m.closed ? ` · ${t("timeline.chart.done")}` : overdue ? ` · ${t("timeline.chart.overdue")}` : ""}`}>
              <Box
                onPointerDown={(e) => (canEdit ? beginDrag(e, m, "move") : onOpen(m))}
                sx={{
                  position: "absolute",
                  left: x,
                  top: (LANE_H - DIAMOND) / 2,
                  width: DIAMOND,
                  height: DIAMOND,
                  bgcolor: m.closed ? DONE_COLOR : cardColor(m),
                  transform: "rotate(45deg)",
                  borderRadius: "3px",
                  border: "2px solid",
                  borderColor: overdue ? "error.main" : "background.paper",
                  cursor: canEdit ? "grab" : "pointer",
                  opacity: drag?.id === m.id ? 0.7 : 1,
                  boxShadow: overdue ? 3 : 1,
                  touchAction: "none",
                  zIndex: 1,
                }}
              />
            </Tooltip>
          );
        })}
      </Box>
    );
  };

  const laneLabelSx = {
    width: LABEL_W,
    flexShrink: 0,
    position: "sticky",
    left: 0,
    zIndex: 4,
    bgcolor: "background.paper",
    borderRight: 1,
    borderColor: "divider",
    display: "flex",
    alignItems: "center",
    gap: 0.5,
    pr: 1,
    overflow: "hidden",
  } as const;

  /** Undated milestones park as chips in the lane's label cell until a date is set. */
  const unscheduledChips = (list: TimelineItem[]) =>
    list
      .filter((m) => !m.startDate && !m.dueDate)
      .map((m) => (
        <Tooltip key={m.id} title={t("timeline.chart.noDate", { title: m.title })}>
          <Chip size="small" variant="outlined" label={m.refLabel} onClick={() => onOpen(m)} sx={{ height: 20 }} />
        </Tooltip>
      ));

  return (
    <>
      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {steps.length > 0 && (
        <Stack direction="row" spacing={1} sx={{ alignItems: "center", mb: 1 }}>
          <Typography variant="body2" sx={{ color: "text.secondary" }}>
            {t("timeline.chart.depth")}
          </Typography>
          <ToggleButtonGroup
            size="small"
            exclusive
            value={currentStep?.rank ?? null}
            onChange={(_, rank: number | null) => {
              const step = steps.find((s) => s.rank === rank);
              if (step) setCollapsed(new Set(step.collapsed));
            }}
            aria-label={t("timeline.chart.depth")}
          >
            {steps.map((s, i) => (
              <ToggleButton key={s.rank} value={s.rank} sx={{ py: 0.25, textTransform: "none" }}>
                {stepLabel(s.rank, i === 0)}
              </ToggleButton>
            ))}
          </ToggleButtonGroup>
        </Stack>
      )}

      <Paper variant="outlined" sx={{ overflow: "auto", maxHeight: "calc(100vh - 240px)" }}>
        <Box sx={{ minWidth: LABEL_W + chartW, position: "relative" }}>
          {/* Header: month bands + day numbers; sticky while scrolling down. */}
          <Box sx={{ display: "flex", position: "sticky", top: 0, zIndex: 3, bgcolor: "background.paper", borderBottom: 2, borderColor: "divider", height: HEADER_H }}>
            <Box sx={{ width: LABEL_W, flexShrink: 0, position: "sticky", left: 0, zIndex: 4, bgcolor: "background.paper", borderRight: 1, borderColor: "divider" }} />
            <Box sx={{ width: chartW, flexShrink: 0 }}>
              <Box sx={{ display: "flex", height: 20 }}>
                {months.map((m, i) => (
                  <Typography
                    key={i}
                    variant="caption"
                    sx={{
                      fontWeight: 600,
                      width: m.days * DAY_W,
                      flexShrink: 0,
                      pl: 0.5,
                      borderLeft: i > 0 ? 1 : 0,
                      borderColor: "divider",
                      whiteSpace: "nowrap",
                      overflow: "hidden"
                    }}>
                    {m.label}
                  </Typography>
                ))}
              </Box>
              <Box sx={{ display: "flex", height: HEADER_H - 20 }}>
                {Array.from({ length: totalDays }, (_, i) => (
                  <Typography
                    key={i}
                    variant="caption"
                    sx={{
                      color: "text.secondary",
                      width: DAY_W,
                      flexShrink: 0,
                      textAlign: "center",
                      fontSize: 10
                    }}>
                    {addDays(chartStart, i).getDate()}
                  </Typography>
                ))}
              </Box>
            </Box>
          </Box>

          {/* Milestone lane: sticky right under the header so milestones stay visible while
              scrolling. In program mode it expands to one row per child project. */}
          {showLane && (
            <>
              <Box sx={{ display: "flex", position: "sticky", top: HEADER_H, zIndex: 3, height: LANE_H, borderBottom: 1, borderColor: "divider", bgcolor: "background.paper" }}>
                <Box sx={{ ...laneLabelSx, pl: milestoneSubLanes.length > 0 ? 0.5 : 1.5 }}>
                  {milestoneSubLanes.length > 0 && (
                    <IconButton
                      size="small"
                      sx={{ p: 0, flexShrink: 0 }}
                      onClick={() => setLaneExpanded((v) => !v)}
                      aria-label={laneExpanded ? t("timeline.chart.hideProjectMilestones") : t("timeline.chart.showProjectMilestones")}
                    >
                      {laneExpanded ? <ExpandMoreIcon fontSize="small" /> : <ChevronRightIcon fontSize="small" />}
                    </IconButton>
                  )}
                  <Typography
                    variant="caption"
                    sx={{
                      fontWeight: 600,
                      color: "text.secondary",
                      flexShrink: 0
                    }}>
                    {t("timeline.chart.milestones")}
                  </Typography>
                  {unscheduledChips(mainLaneItems)}
                </Box>
                {renderLaneChart(mainLaneItems)}
              </Box>
              {/* Per-project rows animate open by height (they must stay DIRECT children of
                  the scroll content - wrapping them would break their sticky pinning). */}
              {milestoneSubLanes.map((lane, i) => (
                <Box
                  key={lane.key}
                  sx={{
                    display: "flex",
                    position: "sticky",
                    top: HEADER_H + LANE_H * (laneExpanded ? i + 1 : 1),
                    zIndex: 3,
                    height: laneExpanded ? LANE_H : 0,
                    overflow: "clip",
                    visibility: laneExpanded ? "visible" : "hidden",
                    transition: "height 200ms ease, top 200ms ease, visibility 200ms",
                    borderBottom: laneExpanded ? 1 : 0,
                    borderColor: "divider",
                    bgcolor: "background.paper",
                  }}
                >
                  <Box sx={{ ...laneLabelSx, pl: 3.5 }}>
                    <Typography
                      variant="caption"
                      noWrap
                      sx={{
                        color: "text.secondary",
                        flexShrink: 0
                      }}>
                      {lane.label}
                    </Typography>
                    {unscheduledChips(lane.items)}
                  </Box>
                  {renderLaneChart(lane.items)}
                </Box>
              ))}
            </>
          )}

          {/* Rows */}
          {groups.map((g) => {
            const isCollapsed = collapsed.has(g.item.id);
            const stripe = cardColor(g.item);
            return (
              <Box key={g.item.id}>
                <TimelineRow
                  item={g.item}
                  depth={0}
                  bar={barOf(g.item)}
                  chartStart={chartStart}
                  chartW={chartW}
                  weekends={weekends}
                  todayX={todayX}
                  canEdit={canEdit}
                  dragging={drag?.id === g.item.id}
                  overdue={isOverdue(g.item)}
                  collapsible={g.children.length > 0}
                  collapsed={isCollapsed}
                  action={groupAction?.(g.item)}
                  onToggleCollapse={() => toggleGroup(g.item.id)}
                  onBeginDrag={beginDrag}
                  onOpen={() => onOpen(g.item)}
                  onScheduleDefault={() => scheduleDefault(g.item)} onFitToWork={() => fitToWork(g.item)}
                />
                <Expandable open={!isCollapsed}>
                  {outline(g.children, collapsed)
                    .filter((r) => r.visible)
                    .map(({ item: c, hasChildren }) => (
                      <TimelineRow
                        key={c.id}
                        item={c}
                        depth={c.depth ?? 1}
                        bar={barOf(c)}
                        chartStart={chartStart}
                        chartW={chartW}
                        weekends={weekends}
                        todayX={todayX}
                        canEdit={canEdit}
                        dragging={drag?.id === c.id}
                        overdue={isOverdue(c)}
                        collapsible={hasChildren}
                        collapsed={collapsed.has(c.id)}
                        stripe={stripe}
                        onToggleCollapse={() => toggleGroup(c.id)}
                        onBeginDrag={beginDrag}
                        onOpen={() => onOpen(c)}
                        onScheduleDefault={() => scheduleDefault(c)} onFitToWork={() => fitToWork(c)}
                      />
                    ))}
                </Expandable>
              </Box>
            );
          })}

          {loose.length > 0 && (
            <>
              {groups.length > 0 && (
                <Box sx={{ display: "flex", height: 28, borderTop: 1, borderColor: "divider" }}>
                  <Box sx={{ width: LABEL_W, flexShrink: 0, position: "sticky", left: 0, zIndex: 2, bgcolor: "board.cell", px: 1.5, display: "flex", alignItems: "center", borderRight: 1, borderColor: "divider" }}>
                    <Typography
                      variant="caption"
                      sx={{
                        fontWeight: 600,
                        color: "text.secondary"
                      }}>
                      {looseLabel}
                    </Typography>
                  </Box>
                  <Box sx={{ width: chartW, flexShrink: 0, bgcolor: "board.cell" }} />
                </Box>
              )}
              {loose.map((it) => (
                <TimelineRow
                  key={it.id}
                  item={it}
                  depth={0}
                  bar={barOf(it)}
                  chartStart={chartStart}
                  chartW={chartW}
                  weekends={weekends}
                  todayX={todayX}
                  canEdit={canEdit}
                  dragging={drag?.id === it.id}
                  overdue={isOverdue(it)}
                  onBeginDrag={beginDrag}
                  onOpen={() => onOpen(it)}
                  onScheduleDefault={() => scheduleDefault(it)} onFitToWork={() => fitToWork(it)}
                />
              ))}
            </>
          )}
        </Box>
      </Paper>
    </>
  );
}

interface TimelineRowProps {
  item: TimelineItem;
  depth: number;
  bar: { start: Date; due: Date } | null;
  chartStart: Date;
  chartW: number;
  weekends: number[];
  todayX: number;
  canEdit: boolean;
  dragging: boolean;
  overdue: boolean;
  collapsible?: boolean;
  collapsed?: boolean;
  /** For children: the parent group's color, shown as a left stripe. */
  stripe?: string;
  action?: ReactNode;
  onToggleCollapse?: () => void;
  onBeginDrag: (e: React.PointerEvent, it: TimelineItem, mode: "move" | "start" | "due") => void;
  onOpen: () => void;
  onScheduleDefault: () => void;
  /** Gives the container the dates its work falls on. */
  onFitToWork: () => void;
}

function TimelineRow({ item, depth, bar, chartStart, chartW, weekends, todayX, canEdit, dragging, overdue, collapsible, collapsed, stripe, action, onToggleCollapse, onBeginDrag, onOpen, onScheduleDefault, onFitToWork }: TimelineRowProps) {
  const { t } = useTranslation();
  const epicLike = isContainer(item);
  // Every bar in its type's color, so a bug reads as a bug here as it does on the board.
  const barColor = item.closed ? DONE_COLOR : cardColor(item);
  const progressPct = item.progress && item.progress.total > 0 ? Math.round((item.progress.done / item.progress.total) * 100) : null;

  const x = bar ? daysBetween(chartStart, bar.start) * DAY_W : 0;
  const w = bar ? (daysBetween(bar.start, bar.due) + 1) * DAY_W - 4 : 0;

  // Where the work under a container falls. Drawn as a line under its bar, in the warning color
  // where it runs outside the bar, or as a ghost bar when the container has no dates of its own.
  const span = item.rollUp ? { start: parseDay(item.rollUp.start), due: parseDay(item.rollUp.due) } : null;
  const spanX = (d: Date) => daysBetween(chartStart, d) * DAY_W;
  const early = span && bar && span.start < bar.start ? { from: span.start, to: addDays(bar.start, -1) } : null;
  const late = span && bar && span.due > bar.due ? { from: addDays(bar.due, 1), to: span.due } : null;

  const dateLabel = bar
    ? t("timeline.chart.dates", { start: fmtDay(bar.start), end: fmtDay(bar.due) })
    : span
      ? t("timeline.chart.fromWork", { start: fmtDay(span.start), end: fmtDay(span.due) })
      : t("timeline.chart.unscheduled");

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
          pr: 0.5,
          cursor: "pointer",
          "&:hover": { bgcolor: "board.bucket" },
        }}
        onClick={onOpen}
      >
        {/* Left stripe grouping a child under its parent (matches the parent's color). */}
        {depth > 0 && stripe && (
          <Box sx={{ position: "absolute", left: 0, top: 0, bottom: 0, width: 4, bgcolor: stripe }} />
        )}
        {epicLike && (
          <IconButton
            size="small"
            sx={{ p: 0, flexShrink: 0, visibility: collapsible ? "visible" : "hidden" }}
            onClick={(e) => {
              e.stopPropagation();
              onToggleCollapse?.();
            }}
            aria-label={collapsed ? t("timeline.chart.expand") : t("timeline.chart.collapse")}
          >
            {collapsed ? <ChevronRightIcon fontSize="small" /> : <ExpandMoreIcon fontSize="small" />}
          </IconButton>
        )}
        {epicLike && (
          <Chip
            size="small"
            label={item.refLabel}
            sx={{ bgcolor: cardColor(item), color: readableText(cardColor(item)), flexShrink: 0 }}
          />
        )}
        <Box sx={{ minWidth: 0, flexGrow: 1 }}>
          <Typography variant="body2" noWrap sx={{
            fontWeight: epicLike && depth === 0 ? 600 : 400
          }}>
            {item.title}
          </Typography>
          <Typography
            variant="caption"
            color={overdue ? "error.main" : "text.secondary"}
            noWrap
            sx={{
              fontWeight: overdue ? 600 : 400,
              display: "block",
              lineHeight: 1
            }}>
            {dateLabel}
            {item.progress && item.progress.total > 0 ? ` · ${t("timeline.chart.progress", { done: item.progress.done, total: item.progress.total })}` : ""}
            {overdue ? ` · ${t("timeline.chart.overdue")}` : ""}
          </Typography>
        </Box>
        {action != null && (
          <Box sx={{ flexShrink: 0 }} onClick={(e) => e.stopPropagation()}>
            {action}
          </Box>
        )}
      </Box>

      {/* Timeline cell */}
      <Box sx={{ width: chartW, flexShrink: 0, position: "relative" }}>
        {weekends.map((i) => (
          <Box key={i} sx={{ position: "absolute", left: i * DAY_W, width: DAY_W, top: 0, bottom: 0, bgcolor: "board.bucket" }} />
        ))}
        <Box sx={{ position: "absolute", left: todayX, width: 0, top: 0, bottom: 0, borderLeft: (theme) => `2px solid ${theme.palette.error.main}`, opacity: 0.6 }} />

        {span && bar && (
          <>
            <Box
              aria-hidden
              sx={{ position: "absolute", left: spanX(span.start) + 2, width: (daysBetween(span.start, span.due) + 1) * DAY_W - 4, bottom: 2, height: 3, borderRadius: 1, bgcolor: barColor, opacity: 0.55 }}
            />
            {[early, late].map(
              (part, i) =>
                part && (
                  <Box
                    key={i}
                    aria-hidden
                    sx={{ position: "absolute", left: spanX(part.from) + 2, width: (daysBetween(part.from, part.to) + 1) * DAY_W - 4, bottom: 2, height: 3, borderRadius: 1, bgcolor: "warning.main" }}
                  />
                ),
            )}
            {(early || late) && (
              <Tooltip title={canEdit ? t("timeline.chart.outsideDatesFix") : t("timeline.chart.outsideDates")}>
                <Box
                  component={canEdit ? "button" : "span"}
                  onClick={canEdit ? onFitToWork : undefined}
                  aria-label={canEdit ? t("timeline.chart.fitToWork") : t("timeline.chart.outsideDates")}
                  sx={{
                    position: "absolute",
                    left: spanX(late ? late.to : bar.due) + DAY_W,
                    bottom: -1,
                    p: 0,
                    border: 0,
                    background: "none",
                    color: "warning.main",
                    fontWeight: 700,
                    fontSize: 13,
                    lineHeight: 1,
                    cursor: canEdit ? "pointer" : "default",
                  }}
                >
                  !
                </Box>
              </Tooltip>
            )}
          </>
        )}
        {!bar && span && (
          <>
            <Tooltip title={t("timeline.chart.ghost")}>
              <Box
                onClick={onOpen}
                sx={{
                  position: "absolute",
                  left: spanX(span.start) + 2,
                  width: Math.max((daysBetween(span.start, span.due) + 1) * DAY_W - 4, DAY_W - 4),
                  top: 7,
                  height: ROW_H - 14,
                  borderRadius: 1,
                  border: "1px dashed",
                  borderColor: barColor,
                  backgroundImage: `repeating-linear-gradient(45deg, ${barColor}55 0 2px, transparent 2px 8px)`,
                  cursor: "pointer",
                }}
              />
            </Tooltip>
            {canEdit && (
              <Button
                size="small"
                variant="text"
                onClick={onFitToWork}
                sx={{ position: "absolute", left: spanX(span.due) + DAY_W + 6, top: 5, textTransform: "none", fontSize: 12, whiteSpace: "nowrap" }}
              >
                {t("timeline.chart.fitToWork")}
              </Button>
            )}
          </>
        )}
        {bar ? (
          <Box
            onPointerDown={(e) => (canEdit ? onBeginDrag(e, item, "move") : onOpen())}
            sx={{
              position: "absolute",
              left: x + 2,
              width: Math.max(w, DAY_W - 4),
              top: 7,
              height: ROW_H - 14,
              borderRadius: 1,
              bgcolor: barColor,
              opacity: dragging ? 0.75 : item.closed ? 0.65 : 1,
              boxShadow: dragging ? 4 : 1,
              // Behind-schedule ring so late work stands out at a glance.
              outline: overdue ? "2px solid" : "none",
              outlineColor: "error.main",
              outlineOffset: "1px",
              color: readableText(barColor),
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
            {/* Progress fill: how much of the item's tasks are complete. */}
            {progressPct != null && (
              <Box sx={{ position: "absolute", left: 0, top: 0, bottom: 0, width: `${progressPct}%`, bgcolor: "rgba(0, 0, 0, 0.28)", pointerEvents: "none" }} />
            )}
            <Box component="span" sx={{ position: "relative", zIndex: 1, overflow: "hidden", textOverflow: "ellipsis", pointerEvents: "none" }}>
              {item.title}
              {progressPct != null ? ` · ${t("timeline.chart.percent", { value: progressPct })}` : ""}
            </Box>
            {canEdit && (
              <>
                <Box
                  onPointerDown={(e) => {
                    e.stopPropagation();
                    onBeginDrag(e, item, "start");
                  }}
                  sx={{ position: "absolute", left: 0, top: 0, bottom: 0, width: 8, cursor: "ew-resize" }}
                />
                <Box
                  onPointerDown={(e) => {
                    e.stopPropagation();
                    onBeginDrag(e, item, "due");
                  }}
                  sx={{ position: "absolute", right: 0, top: 0, bottom: 0, width: 8, cursor: "ew-resize" }}
                />
              </>
            )}
          </Box>
        ) : (
          canEdit && !span && (
            <Button
              size="small"
              variant="text"
              onClick={onScheduleDefault}
              sx={{ position: "absolute", left: todayX + 6, top: 5, textTransform: "none", fontSize: 12 }}
            >
              {t("timeline.chart.schedule")}
            </Button>
          )
        )}
      </Box>
    </Box>
  );
}
