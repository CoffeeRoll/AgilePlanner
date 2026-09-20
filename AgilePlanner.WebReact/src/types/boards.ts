/**
 * Boards and their structure: columns, swimlanes, and the payloads that reorder them.
 *
 * Split out of a single 1,094-line `types.ts` (Specs/CodeQualityReview.md D4). `types.ts` still
 * re-exports every name, so this is a change to where things live and not to how they are imported.
 */

export interface BoardDto {
  id: number;
  projectId: number;
  /** Set for a sprint's board; null for the project-level board. */
  sprintId?: number | null;
  name: string;
  createdAt: string;
  updatedAt: string;
  createdByName: string;
}

export interface BoardColumnDto {
  id: number;
  boardId: number;
  name: string;
  position: number;
  wipLimit?: number | null;
  /** The workflow state this column displays; cards are placed on the board by state. */
  mappedState?: string | null;
}

export interface SwimlaneDto {
  id: number;
  boardId: number;
  name: string;
  position: number;
}

export interface CreateBoardDto {
  projectId: number;
  name?: string | null;
}

export interface CreateBoardColumnDto {
  boardId: number;
  name: string;
  position: number;
  wipLimit?: number | null;
  /** The workflow state this column displays; defaults to the column name. */
  mappedState?: string | null;
}

export interface UpdateBoardColumnDto {
  name: string;
  position: number;
  wipLimit?: number | null;
  /** Null leaves the mapped state unchanged. */
  mappedState?: string | null;
}

export interface CreateSwimlaneDto {
  boardId: number;
  name: string;
  position: number;
}
