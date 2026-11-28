import type { ProgramChildDto, ProgramTimelineItemDto } from "../../types";
import { startOfDay } from "./dates";
import { isOverdueOn } from "../../overdue";
import type { MilestoneSubLane, TimelineGroup, TimelineItem } from "./TimelineChart";

/** Chart-ready shape of a program's master timeline. */
export interface ProgramTimelineModel {
  /** The program's own Program Epics, each grouping the child items parented to it. */
  groups: TimelineGroup[];
  /** Child items outside any of the program's Program Epics ("Not in a Program Epic"). */
  loose: TimelineItem[];
  /** The program's OWN milestones (main lane). */
  milestones: TimelineItem[];
  /** One row per DIRECT child project, carrying that project's milestones. */
  milestoneSubLanes: MilestoneSubLane[];
  /** Assignable child items for the bulk-assign dialog (epic-level, never milestones). */
  candidates: ProgramTimelineItemDto[];
}

/**
 * Chart ordering by planned start, undated items last. ISO date strings ("2026-03-01")
 * compare correctly lexically, so no parsing is needed; the "9999" sentinel sinks anything
 * without a start. Shared so a project timeline ordered by start reads exactly like a
 * program's, which is always ordered this way.
 */
export const byStartDate = <T extends { startDate?: string | null }>(a: T, b: T): number =>
  (a.startDate ?? "9999").localeCompare(b.startDate ?? "9999");

/** A run of calendar days as ISO dates, both ends included. */
export interface DaySpan {
  start: string;
  due: string;
}

/**
 * The days the open cards under each container fall on, at any depth: where its work is actually
 * scheduled, whatever its own dates say. The server works out the same for a program timeline
 * (`ContainerSpans`), whose child projects' work is not loaded here.
 *
 * A card counts with its own dates, one date alone as that day; `counts` leaves out what should not
 * stretch a span (markers and closed cards). A chain that loops is followed once round.
 */
export function rollUpSpans<T>(
  items: readonly T[],
  id: (t: T) => number,
  parentOf: (t: T) => number | null | undefined,
  dates: (t: T) => { start?: string | null; due?: string | null },
  counts: (t: T) => boolean,
): Map<number, DaySpan> {
  const byId = new Map(items.map((t) => [id(t), t]));
  const spans = new Map<number, DaySpan>();
  for (const t of items) {
    if (!counts(t)) continue;
    const { start, due } = dates(t);
    const s = (start ?? due)?.slice(0, 10);
    const d = (due ?? start)?.slice(0, 10);
    if (!s || !d) continue;
    const seen = new Set<number>();
    for (let parent = parentOf(t); parent != null && byId.has(parent) && !seen.has(parent); parent = parentOf(byId.get(parent)!)) {
      seen.add(parent);
      const span = spans.get(parent);
      spans.set(parent, span ? { start: s < span.start ? s : span.start, due: d > span.due ? d : span.due } : { start: s, due: d });
    }
  }
  return spans;
}

export const toTimelineItem = (it: ProgramTimelineItemDto): TimelineItem => ({
  id: it.cardId,
  refLabel: `${it.projectKey}-${it.number}`,
  title: it.title,
  type: it.type,
  color: it.color,
  typeColor: it.typeColor,
  startDate: it.startDate,
  dueDate: it.dueDate,
  progress: it.timelineMarker ? undefined : { done: it.doneTasks, total: it.totalTasks },
  closed: it.completed,
  level: it.levelRank,
  rollUp: it.rollUpStartDate && it.rollUpDueDate ? { start: it.rollUpStartDate.slice(0, 10), due: it.rollUpDueDate.slice(0, 10) } : null,
});

/** A container at the top of the timeline, with everything under it in tree order and its depth. */
export interface Nested<T> {
  root: T;
  descendants: { item: T; depth: number }[];
}

/**
 * Lays items out as trees for the timeline: each container whose parent is not on the timeline is
 * the top of a group, with everything under it at any depth below it, each at its depth. Work that
 * sits in no container on the timeline is loose. Markers are not passed in; they have a lane.
 *
 * `order` sorts the tops and each container's direct children. A loop the server never allows is
 * followed once round and no further.
 */
export function nest<T>(
  items: readonly T[],
  id: (t: T) => number,
  parentOf: (t: T) => number | null | undefined,
  isContainer: (t: T) => boolean,
  order: (a: T, b: T) => number = () => 0,
): { groups: Nested<T>[]; loose: T[] } {
  const ids = new Set(items.map(id));
  const onTimeline = (t: T) => {
    const parent = parentOf(t);
    return parent != null && ids.has(parent);
  };
  const childrenOf = new Map<number, T[]>();
  for (const t of items) {
    const parent = parentOf(t);
    if (parent == null || !ids.has(parent)) continue;
    childrenOf.set(parent, [...(childrenOf.get(parent) ?? []), t]);
  }
  const seen = new Set<number>();
  const walk = (t: T, depth: number, into: { item: T; depth: number }[]) => {
    for (const child of [...(childrenOf.get(id(t)) ?? [])].sort(order)) {
      if (seen.has(id(child))) continue;
      seen.add(id(child));
      into.push({ item: child, depth });
      walk(child, depth + 1, into);
    }
  };
  const groups = items
    .filter((t) => isContainer(t) && !onTimeline(t))
    .sort(order)
    .map((root) => {
      seen.add(id(root));
      const descendants: { item: T; depth: number }[] = [];
      walk(root, 1, descendants);
      return { root, descendants };
    });
  return { groups, loose: items.filter((t) => !isContainer(t) && !onTimeline(t)).sort(order) };
}

/** A row under a timeline group's container, as the chart shows it. */
export interface OutlineRow<T> {
  item: T;
  /** Rows sit under it, so it can be expanded and collapsed. */
  hasChildren: boolean;
  /** Every container above it in the group is expanded. */
  visible: boolean;
}

/**
 * Which of a group's rows show while some of its containers are collapsed. The rows come in tree
 * order with their depth, as `nest` lays them out, so a row's children are the deeper rows after
 * it, up to the next row at its own depth or above. The group's own container is not among them.
 */
export function outline<T extends { id: number; depth?: number }>(
  rows: readonly T[],
  collapsed: ReadonlySet<number>,
): OutlineRow<T>[] {
  // The containers above the current row, each with whether the rows under it show.
  const above: { depth: number; shows: boolean }[] = [];
  return rows.map((item, i) => {
    const depth = item.depth ?? 1;
    while (above.length > 0 && above[above.length - 1].depth >= depth) above.pop();
    const visible = above.length === 0 || above[above.length - 1].shows;
    const next = rows[i + 1];
    above.push({ depth, shows: visible && !collapsed.has(item.id) });
    return { item, hasChildren: next != null && (next.depth ?? 1) > depth, visible };
  });
}

/** One setting of the timeline's depth control: containers shown down to a level. */
export interface DepthStep {
  /** The rank shown down to: containers on it and below are collapsed. 0 opens everything. */
  rank: number;
  collapsed: Set<number>;
}

/**
 * The depth control's settings for the containers that hold rows, top level first: the top
 * containers alone, then one level more at each step, and last everything down to the work.
 * Empty when nothing can be collapsed.
 */
export function depthSteps(containers: readonly { id: number; level?: number | null }[]): DepthStep[] {
  const ranks = [...new Set(containers.map((c) => c.level ?? 0).filter((r) => r > 0))].sort((a, b) => b - a);
  if (ranks.length === 0) return [];
  return [...ranks, 0].map((rank) => ({
    rank,
    collapsed: new Set(containers.filter((c) => (c.level ?? 0) <= rank).map((c) => c.id)),
  }));
}

/**
 * Groups a program timeline for the chart. Each container at the top of a tree (the program's own,
 * and any child item whose parent is not on this timeline) becomes a group, with everything under
 * it nested beneath at its depth. Work and containers that sit in nothing on this timeline stay
 * visible in the loose section, so nothing silently disappears. Own milestones ride the main lane;
 * each direct child's milestones fill that project's sub-lane.
 */
export function buildProgramTimeline(
  items: ProgramTimelineItemDto[],
  children: ProgramChildDto[],
  programId: number,
): ProgramTimelineModel {
  const bars = items.filter((it) => !it.timelineMarker);
  const allMilestones = items.filter((it) => it.timelineMarker);
  // The program's own containers head the groups; a child project's container with no parent here
  // is loose, as an unparented epic always was.
  const own = (it: ProgramTimelineItemDto) => it.projectId === programId;
  const { groups, loose } = nest(
    bars,
    (it) => it.cardId,
    (it) => it.parentId,
    (it) => own(it),
    byStartDate,
  );
  return {
    groups: groups.map((g) => ({
      item: toTimelineItem(g.root),
      children: g.descendants.map((d) => ({ ...toTimelineItem(d.item), depth: d.depth })),
    })),
    loose: loose.map(toTimelineItem),
    milestones: allMilestones.filter((it) => own(it)).map(toTimelineItem),
    milestoneSubLanes: children.map((child) => ({
      key: String(child.projectId),
      label: `${child.key} · ${child.name}`,
      items: allMilestones.filter((it) => it.projectId === child.projectId).map(toTimelineItem),
    })),
    candidates: bars.filter((it) => !own(it)),
  };
}

/**
 * Behind schedule for a timeline item. The rule itself lives in `overdue.ts` - the Epics page asks
 * the same question about a card, and one definition of "late" is the point.
 */
export function isOverdue(item: TimelineItem, today: Date = startOfDay(new Date())): boolean {
  return isOverdueOn(item.dueDate, item.closed ?? false, item.progress, today);
}
