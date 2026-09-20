/**
 * Test plans, their reusable step sets, and the runs that record outcomes.
 *
 * Split out of a single 1,094-line `types.ts` (Specs/CodeQualityReview.md D4). `types.ts` still
 * re-exports every name, so this is a change to where things live and not to how they are imported.
 */

export interface TestPlanStepDto {
  id: number;
  position: number;
  description: string;
  expectedResult: string;
  notes?: string | null;
  imageDataUrl?: string | null;
  /** When set, this entry references a reusable set (content empty; resolve from the library). */
  testStepTemplateId?: number | null;
}

export interface TestPlanDto {
  id: number;
  projectId: number;
  number: number;
  /** Display ref, e.g. "TST-3". */
  refCode: string;
  title: string;
  /** Markdown preamble: purpose, preconditions, environment. */
  body: string;
  status: string;
  createdAt: string;
  updatedAt: string;
  createdByName: string;
  // Browse-list enrichment (populated on list responses; default/null on single GETs).
  /** Effective step count (referenced sets expanded). */
  stepCount: number;
  /** How many times this plan has been run. */
  runCount: number;
  /** The latest run's status, or null if never run. */
  lastRunStatus?: string | null;
  /** The latest run's start time, or null if never run. */
  lastRunAt?: string | null;
  /** Ordered steps; null on list responses (populated on single-plan GETs). */
  steps?: TestPlanStepDto[] | null;
}

/** One step in a bulk steps save; id null = new step. Order = array order. */
export interface SaveTestPlanStepDto {
  id?: number | null;
  description: string;
  expectedResult: string;
  notes?: string | null;
  imageDataUrl?: string | null;
  /** Set to save a reference to a reusable set (content fields ignored). */
  testStepTemplateId?: number | null;
}

/** A reusable set of test steps from the project's library. */
export interface TestStepTemplateDto {
  id: number;
  projectId: number;
  number: number;
  /** Display ref, e.g. "SET-2". */
  refCode: string;
  name: string;
  /** Steps as JSON (the SaveTestPlanStepDto shape without ids). */
  stepsJson: string;
  /** How many plans live-reference this set (blast radius). Enriched on list responses. */
  usedByPlanCount: number;
  createdAt: string;
  updatedAt: string;
  createdByName: string;
}

export interface CreateTestStepTemplateDto {
  projectId: number;
  name: string;
  stepsJson: string;
}

export interface UpdateTestStepTemplateDto {
  name: string;
  stepsJson: string;
}

export interface TestRunStepDto {
  id: number;
  position: number;
  description: string;
  expectedResult: string;
  imageDataUrl?: string | null;
  /** "pending" | "passed" | "failed" | "partial" | "skipped" (freeform). */
  status: string;
  notes?: string | null;
}

export interface TestRunDto {
  id: number;
  testPlanId: number;
  projectId: number;
  number: number;
  /** Display ref, e.g. "RUN-4". */
  refCode: string;
  planRefCode: string;
  planTitle: string;
  /** "in-progress" | "passed" | "failed" | "partial" | "aborted" (freeform). */
  status: string;
  startedAt: string;
  completedAt?: string | null;
  notes?: string | null;
  createdByName: string;
  /** Null on list responses; populated on single-run GETs. */
  steps?: TestRunStepDto[] | null;
}

export interface UpdateTestRunDto {
  status: string;
  notes?: string | null;
}

export interface UpdateTestRunStepDto {
  status: string;
  notes?: string | null;
}

export interface CreateTestPlanDto {
  projectId: number;
  title: string;
  body?: string | null;
  status?: string | null;
}

export interface UpdateTestPlanDto {
  title: string;
  body: string;
  status: string;
}
