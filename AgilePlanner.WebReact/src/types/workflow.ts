/**
 * Workflow states: the per-card-type lifecycle a board's columns map onto.
 *
 * Split out of a single 1,094-line `types.ts` (Specs/CodeQualityReview.md D4). `types.ts` still
 * re-exports every name, so this is a change to where things live and not to how they are imported.
 */
import { CardType } from "./cards";

export interface WorkflowStateDto {
  id: number;
  projectId: number;
  cardType: CardType;
  name: string;
  position: number;
  /** Built-in "New"/"Closed" - cannot be edited or deleted. */
  isFixed: boolean;
}

export interface CreateWorkflowStateDto {
  cardType: CardType;
  name: string;
}
