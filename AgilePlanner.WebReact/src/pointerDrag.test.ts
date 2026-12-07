import { describe, expect, it } from "vitest";
import { EDGE, MAX_SCROLL_STEP, edgeScroll, movedPast, reaches } from "./pointerDrag";

describe("movedPast", () => {
  it("holds within the slop and lifts beyond it", () => {
    expect(movedPast(3, 0, 4)).toBe(false);
    expect(movedPast(0, -4, 4)).toBe(false);
    expect(movedPast(3, 3, 4)).toBe(true);
    expect(movedPast(-5, 0, 4)).toBe(true);
  });
});

describe("edgeScroll", () => {
  it("leaves the middle of a box still", () => {
    expect(edgeScroll(500, 0, 1000)).toBe(0);
    expect(edgeScroll(EDGE, 0, 1000)).toBe(0);
    expect(edgeScroll(1000 - EDGE, 0, 1000)).toBe(0);
  });

  it("scrolls toward the edge the pointer is near, fastest at the edge", () => {
    expect(edgeScroll(0, 0, 1000)).toBe(-MAX_SCROLL_STEP);
    expect(edgeScroll(1000, 0, 1000)).toBe(MAX_SCROLL_STEP);
    const near = edgeScroll(1000 - 4, 0, 1000);
    const nearer = edgeScroll(1000 - 1, 0, 1000);
    expect(near).toBeGreaterThan(0);
    expect(nearer).toBeGreaterThanOrEqual(near);
    expect(edgeScroll(110, 100, 1100)).toBeLessThan(0);
  });

  it("keeps a still middle in a small box", () => {
    // 100px tall: the zones shrink to a quarter each, so the middle half does not scroll.
    expect(edgeScroll(50, 0, 100)).toBe(0);
    expect(edgeScroll(30, 0, 100)).toBe(0);
    expect(edgeScroll(10, 0, 100)).toBeLessThan(0);
  });

  it("does nothing for a box with no size", () => {
    expect(edgeScroll(0, 0, 0)).toBe(0);
  });
});

describe("reaches", () => {
  const board = { left: 12, top: 200, right: 363, bottom: 800 };

  it("takes a pointer inside the box", () => {
    expect(reaches(100, 300, board, "x")).toBe(true);
    expect(reaches(100, 300, board, "y")).toBe(true);
  });

  it("takes a pointer just past the edge it scrolls toward, as in a phone's margin", () => {
    expect(reaches(370, 300, board, "x")).toBe(true);
    expect(reaches(363 + EDGE + 1, 300, board, "x")).toBe(false);
  });

  it("leaves a box the pointer is beside rather than level with", () => {
    // Beside a planning bucket, in the next column: that bucket does not scroll up or down.
    expect(reaches(370, 790, board, "y")).toBe(false);
    expect(reaches(100, 820, board, "x")).toBe(false);
  });
});
