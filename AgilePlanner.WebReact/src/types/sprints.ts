/**
 * Sprints, and the dateless boards that are sprints under another name.
 *
 * Split out of a single 1,094-line `types.ts` (Specs/CodeQualityReview.md D4). `types.ts` still
 * re-exports every name, so this is a change to where things live and not to how they are imported.
 */

export enum SprintStatus {
  Planned = 0,
  Active = 1,
  Completed = 2,
}

export interface SprintDto {
  id: number;
  projectId: number;
  name: string;
  goal?: string | null;
  startDate?: string | null;
  endDate?: string | null;
  isActive: boolean;
  status: SprintStatus;
  committedPoints?: number | null;
  /** Contents roll-up, enriched on LIST responses only - so the browse list never fetches a
   * sprint's cards just to draw a progress bar. See Specs/SprintsPage.md. */
  itemCount: number;
  doneItemCount: number;
  /** Raw live sums. The "prefer committedPoints when a completed sprint captured a scope" rule is
   * presentation and lives in sprintBrowse.ts / reports.ts, not on the server. */
  totalPoints: number;
  donePoints: number;
  completedAt?: string | null;
  createdAt: string;
  updatedAt: string;
}

/** One scope change on an active sprint (card added/removed mid-flight); title and points
 * are snapshots from the moment of the change. */
export interface SprintScopeEventDto {
  id: number;
  sprintId: number;
  cardId: number;
  cardTitle: string;
  storyPoints?: number | null;
  /** True when the card entered the sprint; false when it left. */
  added: boolean;
  occurredAt: string;
}

export interface UpdateSprintDto {
  name: string;
  goal?: string | null;
  startDate?: string | null;
  endDate?: string | null;
  status: SprintStatus;
}

export interface CreateSprintDto {
  projectId: number;
  name: string;
  goal?: string | null;
  startDate?: string | null;
  endDate?: string | null;
}
