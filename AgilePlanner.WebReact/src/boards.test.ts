import { describe, expect, it } from "vitest";
import { projectBoard, projectBoardPath } from "./boards";
import type { BoardDto } from "./types";

const board = (id: number, sprintId: number | null): BoardDto => ({
  id,
  projectId: 3,
  sprintId,
  name: `Board ${id}`,
  createdAt: "2026-10-01T00:00:00Z",
  updatedAt: "2026-10-01T00:00:00Z",
  createdByName: "Someone",
});

describe("a project's board", () => {
  /** Sprint boards come back in the same list, and are not the one the Board page shows. */
  it("is the board with no sprint, wherever it sits in the list", () => {
    expect(projectBoard([board(7, 2), board(5, null), board(8, 4)])?.id).toBe(5);
  });

  it("falls back to the first board, and to none when there are none", () => {
    expect(projectBoard([board(7, 2), board(8, 4)])?.id).toBe(7);
    expect(projectBoard([])).toBeUndefined();
  });

  it("lives under its project, like every other page of a project", () => {
    expect(projectBoardPath(12)).toBe("/projects/12/board");
  });
});
