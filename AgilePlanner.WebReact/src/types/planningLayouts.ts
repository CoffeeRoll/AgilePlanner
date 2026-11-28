/** One column of a planning layout. */
export interface PlanningLayoutColumnDto {
  kind: "backlog" | "sprints" | "level";
  /** The level a "level" column shows; null for the others. */
  levelId?: number | null;
}

/** A saved arrangement of the planning page (Specs/PlanningLayouts.md). */
export interface PlanningLayoutDto {
  id: number;
  name: string;
  /** The project it is shared with; null for a personal layout, seen in every project. */
  projectId?: number | null;
  /** The caller made it. */
  isMine: boolean;
  sortOrder: number;
  updatedAt: string;
  /** Left to right. */
  columns: PlanningLayoutColumnDto[];
}

/** A new layout, or a change to one; on a change, an unset member is left as it is. */
export interface SavePlanningLayoutDto {
  name?: string;
  columns?: PlanningLayoutColumnDto[];
  sortOrder?: number;
  /** On create: share it with the project, which takes a project admin. */
  shared?: boolean;
}
