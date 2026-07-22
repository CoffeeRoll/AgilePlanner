import { CardType, type ProgramChildDto, type ProgramTimelineItemDto } from "../../types";
import { parseDay, startOfDay } from "./dates";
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

export const toTimelineItem = (it: ProgramTimelineItemDto): TimelineItem => ({
  id: it.cardId,
  refLabel: `${it.projectKey}-${it.number}`,
  title: it.title,
  type: it.type,
  color: it.color,
  startDate: it.startDate,
  dueDate: it.dueDate,
  progress: it.type === CardType.Milestone ? undefined : { done: it.doneTasks, total: it.totalTasks },
  closed: it.completed,
});

/**
 * Groups a program timeline for the chart. Own Program Epics become groups (sorted by
 * start) with their parented child items nested beneath; every other child item — including
 * epics that predate the parenting and keep a null parent, or point at a Program Epic that
 * is no longer on this timeline — stays visible in the loose section, so nothing silently
 * disappears. Own milestones ride the main lane; each direct child's milestones fill that
 * project's sub-lane.
 */
export function buildProgramTimeline(
  items: ProgramTimelineItemDto[],
  children: ProgramChildDto[],
  programId: number,
): ProgramTimelineModel {
  const ownEpics = items.filter((it) => it.type === CardType.ProgramEpic && it.projectId === programId).sort(byStartDate);
  const ownEpicIds = new Set(ownEpics.map((it) => it.cardId));
  const childItems = items.filter((it) => it.type !== CardType.Milestone && !ownEpicIds.has(it.cardId));
  const allMilestones = items.filter((it) => it.type === CardType.Milestone);
  return {
    groups: ownEpics.map((pe) => ({
      item: toTimelineItem(pe),
      children: childItems.filter((c) => c.programEpicId === pe.cardId).sort(byStartDate).map(toTimelineItem),
    })),
    loose: childItems
      .filter((c) => c.programEpicId == null || !ownEpicIds.has(c.programEpicId))
      .sort(byStartDate)
      .map(toTimelineItem),
    milestones: allMilestones.filter((it) => it.projectId === programId).map(toTimelineItem),
    milestoneSubLanes: children.map((child) => ({
      key: String(child.projectId),
      label: `${child.key} · ${child.name}`,
      items: allMilestones.filter((it) => it.projectId === child.projectId).map(toTimelineItem),
    })),
    candidates: childItems,
  };
}

/**
 * Behind schedule: past due and neither closed nor 100% done. A card due today is not yet
 * overdue. Mirrors ProgramPlanning.IsOverdue on the server.
 */
export function isOverdue(item: TimelineItem, today: Date = startOfDay(new Date())): boolean {
  if (item.closed) return false;
  if (item.progress && item.progress.total > 0 && item.progress.done === item.progress.total) return false;
  return item.dueDate != null && parseDay(item.dueDate) < today;
}
