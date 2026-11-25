import { describe, expect, it } from "vitest";
import { moveItem } from "./checklistOrder";

describe("moveItem", () => {
  it("moves an item down to the index it is dropped on", () => {
    expect(moveItem([1, 2, 3, 4], 1, 2)).toEqual([2, 3, 1, 4]);
  });

  it("moves an item up", () => {
    expect(moveItem([1, 2, 3, 4], 4, 0)).toEqual([4, 1, 2, 3]);
  });

  it("returns null when the item would stay where it is", () => {
    expect(moveItem([1, 2, 3], 2, 1)).toBeNull();
  });

  it("returns null past either end, so Alt+Up on the first item saves nothing", () => {
    expect(moveItem([1, 2, 3], 1, -1)).toBeNull();
    expect(moveItem([1, 2, 3], 3, 3)).toBeNull();
  });

  it("returns null for an id that is not in the list", () => {
    expect(moveItem([1, 2, 3], 9, 0)).toBeNull();
  });
});
