import { describe, expect, it } from "vitest";
import { nextSprintName } from "./sprints";

describe("the name offered for a new sprint", () => {
  it("counts up the number at the end of the newest sprint's name", () => {
    expect(nextSprintName([{ id: 3, name: "Sprint 15" }, { id: 2, name: "Sprint 14" }])).toBe("Sprint 16");
    expect(nextSprintName([{ id: 1, name: "S09" }])).toBe("S10");
  });

  it("offers nothing when the name ends in no number, or there is no sprint", () => {
    expect(nextSprintName([{ id: 1, name: "Sprint 15 - Checkout" }])).toBe("");
    expect(nextSprintName([])).toBe("");
  });
});
