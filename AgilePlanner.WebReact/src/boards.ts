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
 * Where a project's board is: under the project, like every other page of a project, so the URL
 * alone says which project the shell is showing.
 */
export const projectBoardPath = (projectId: number) => `/projects/${projectId}/board`;

/**
 * The column a phone's board is on, from how far it has scrolled (Specs/MobileLayout.md D2): the
 * nearest column start, each column `step` pixels after the one before. Scrolled to the end it is
 * the last column, whose start the box cannot reach while the column before it peeks in.
 */
export function columnAtScroll(scrollLeft: number, maxScroll: number, step: number, count: number): number {
  if (count <= 0) return 0;
  if (maxScroll > 0 && scrollLeft >= maxScroll - 1) return count - 1;
  if (step <= 0) return 0;
  return Math.min(count - 1, Math.max(0, Math.round(scrollLeft / step)));
}
