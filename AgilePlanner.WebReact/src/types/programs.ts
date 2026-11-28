/**
 * Programs: the timeline and roll-up across several projects.
 *
 * Split out of a single 1,094-line `types.ts` (Specs/CodeQualityReview.md D4). `types.ts` still
 * re-exports every name, so this is a change to where things live and not to how they are imported.
 */
import { CardType } from "./cards";

/** The program master timeline (GET programs/{id}/timeline). */
export interface ProgramTimelineDto {
  programId: number;
  programName: string;
  programKey: string;
  children: ProgramChildDto[];
  items: ProgramTimelineItemDto[];
}

export interface ProgramChildDto {
  projectId: number;
  name: string;
  key: string;
  isProgram: boolean;
}

export interface ProgramTimelineItemDto {
  cardId: number;
  projectId: number;
  projectKey: string;
  number: number;
  title: string;
  /** The card's type id. Render and group by the fields below, not by comparing this. */
  type: CardType;
  /** The card's own color; null means its type's. */
  color?: string | null;
  /** The type's color, as the server sends it. */
  typeColor: string;
  startDate?: string | null;
  dueDate?: string | null;
  /** The card's parent, wherever it is. */
  parentId?: number | null;
  /** The parent when it is in another project (the program above): an older name for parentId. */
  programEpicId?: number | null;
  /** A single-date marker rather than a bar. */
  timelineMarker: boolean;
  /** The rank of the level the card's type sits on; null for a marker. */
  levelRank?: number | null;
  doneTasks: number;
  totalTasks: number;
  /** The first and last day the open cards under it fall on, at any depth and in any project of
   * the program; null when none is dated. Where its work is actually scheduled. */
  rollUpStartDate?: string | null;
  rollUpDueDate?: string | null;
  /** The card's workflow state is Closed - drives check-off and overdue detection. */
  completed: boolean;
}

/** Per-child-project health rollup (GET programs/{id}/report). */
export interface ProgramReportDto {
  programId: number;
  programName: string;
  programKey: string;
  /** The program's own items (Program Epics count as the epics). */
  own: ProgramReportRowDto;
  /** One row per direct child, aggregated over that child's whole subtree. */
  rows: ProgramReportRowDto[];
}

export interface ProgramReportRowDto {
  projectId: number;
  key: string;
  name: string;
  isProgram: boolean;
  doneTasks: number;
  totalTasks: number;
  completedEpics: number;
  totalEpics: number;
  overdueEpics: number;
  completedMilestones: number;
  totalMilestones: number;
  overdueMilestones: number;
  nextMilestoneTitle?: string | null;
  nextMilestoneDate?: string | null;
  nextMilestoneOverdue: boolean;
}
