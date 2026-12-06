import { describe, expect, it } from "vitest";
import { columnAtScroll, projectBoard, projectBoardPath } from "./boards";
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

/**
 * A phone's board: five columns 300px wide with 16px between, in a 350px box, so each column after
 * the first starts 316px after the one before and the box scrolls 1264 - 50 = 1214px at most.
 */
describe("the column a phone's board is on", () => {
  const step = 316;
  const max = 4 * step + 300 - 350;

  it("is the column whose start is nearest", () => {
    expect(columnAtScroll(0, max, step, 5)).toBe(0);
    expect(columnAtScroll(150, max, step, 5)).toBe(0);
    expect(columnAtScroll(170, max, step, 5)).toBe(1);
    expect(columnAtScroll(2 * step, max, step, 5)).toBe(2);
  });

  it("is the last column once the box has scrolled as far as it goes", () => {
    expect(columnAtScroll(max, max, step, 5)).toBe(4);
  });

  it("is the first column of a board that does not scroll, or has no columns", () => {
    expect(columnAtScroll(0, 0, step, 1)).toBe(0);
    expect(columnAtScroll(0, 0, 0, 0)).toBe(0);
  });
});
