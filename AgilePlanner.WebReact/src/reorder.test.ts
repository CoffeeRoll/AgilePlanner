import { describe, expect, it } from "vitest";
import { moveByIndex } from "./reorder";

/**
 * Drag-and-drop ordering arithmetic.
 *
 * Asymmetric, and wrong in exactly one direction if the removal and the destination are read in
 * the wrong order - which is why it is here rather than inside a component where only one
 * direction tends to get tried by hand.
 */

describe("moveByIndex", () => {
  const list = ["a", "b", "c", "d"];

  it("moves an item down into the destination's place", () => {
    expect(moveByIndex(list, 0, 2)).toEqual(["b", "c", "a", "d"]);
  });

  it("moves an item up into the destination's place", () => {
    // The direction the off-by-one hides in: removing first shifts every later index down by one,
    // so reading the destination before the removal is correct going one way and short going the
    // other.
    expect(moveByIndex(list, 3, 1)).toEqual(["a", "d", "b", "c"]);
  });

  it("moves between neighbours in both directions", () => {
    expect(moveByIndex(list, 1, 2)).toEqual(["a", "c", "b", "d"]);
    expect(moveByIndex(list, 2, 1)).toEqual(["a", "c", "b", "d"]);
  });

  it("keeps every item, so a drag can never lose one", () => {
    const after = moveByIndex(list, 0, 3);
    expect([...after].sort()).toEqual([...list].sort());
    expect(after).toHaveLength(list.length);
  });

  it("does nothing for a no-op or an index outside the list", () => {
    // A row somebody else deleted while the drag was in flight must not reshuffle the rest.
    expect(moveByIndex(list, 2, 2)).toEqual(list);
    expect(moveByIndex(list, 9, 1)).toEqual(list);
    expect(moveByIndex(list, 1, 9)).toEqual(list);
    expect(moveByIndex(list, -1, 1)).toEqual(list);
  });

  it("returns a copy rather than mutating the input", () => {
    // The caller holds query data, which must not be edited underneath the cache.
    const original = [...list];
    moveByIndex(list, 0, 3);
    expect(list).toEqual(original);
  });
});
