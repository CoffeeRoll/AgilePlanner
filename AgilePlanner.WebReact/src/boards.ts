import type { BoardDto } from "./types";

/**
 * The project's own board: the one with no sprint. Each sprint has a board too, created the first
 * time it is shown, and it is reached through the project board's `?sprint=` rather than a URL of
 * its own.
 */
export function projectBoard(boards: readonly BoardDto[]): BoardDto | undefined {
  return boards.find((b) => b.sprintId == null) ?? boards[0];
}

/**
 * Where a project's board is: under the project, like every other page of a project (AP-29). It
 * was `/boards/:boardId`, which named no project, so the shell had to fetch the board to find out
 * which project it was showing.
 */
export const projectBoardPath = (projectId: number) => `/projects/${projectId}/board`;
