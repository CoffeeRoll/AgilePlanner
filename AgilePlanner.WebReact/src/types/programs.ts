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
  /** 3=Epic (child project), 5=ProgramEpic, 6=Milestone. */
  type: CardType;
  /** The card's own color; null means its type's. */
  color?: string | null;
  /** The type's color, as the server sends it (AP-27). */
  typeColor: string;
  startDate?: string | null;
  dueDate?: string | null;
  programEpicId?: number | null;
  doneTasks: number;
  totalTasks: number;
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
