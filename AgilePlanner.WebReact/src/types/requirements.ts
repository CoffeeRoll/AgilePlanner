/**
 * Requirements: what must be built, linked to the work that implements it.
 *
 * Split out of a single 1,094-line `types.ts` (Specs/CodeQualityReview.md D4). `types.ts` still
 * re-exports every name, so this is a change to where things live and not to how they are imported.
 */

/** A requirement document: WHAT must be built, linked via the reference graph to the wiki
 * pages that elaborate it and the work items / PRs that implement it. */
export interface RequirementDto {
  id: number;
  projectId: number;
  number: number;
  /** Display ref, e.g. "REQ-7". */
  refCode: string;
  title: string;
  body: string;
  status: string;
  createdAt: string;
  updatedAt: string;
  createdByName: string;
  /** How many resources this requirement links to (both directions) - the "is anything
   * implementing/documenting this?" signal. 0 = never referenced anything. LIST responses only. */
  linkCount: number;
}

export interface CreateRequirementDto {
  projectId: number;
  title: string;
  body?: string | null;
  status?: string | null;
}

export interface UpdateRequirementDto {
  title: string;
  body: string;
  status: string;
}
