import { describe, expect, it } from "vitest";
import { SprintStatus, type SprintDto } from "./types";
import { filterSortSprints, sprintProgress, type SprintBrowseOptions } from "./sprintBrowse";

const sprint = (over: Partial<SprintDto> & { id: number; name: string }): SprintDto => ({
  projectId: 1,
  goal: null,
  startDate: null,
  endDate: null,
  isActive: false,
  status: SprintStatus.Planned,
  committedPoints: null,
  itemCount: 0,
  doneItemCount: 0,
  totalPoints: 0,
  donePoints: 0,
  completedAt: null,
  createdAt: "2026-01-01T00:00:00Z",
  updatedAt: "2026-01-01T00:00:00Z",
  ...over,
});

const opts = (over: Partial<SprintBrowseOptions> = {}): SprintBrowseOptions => ({
  search: "",
  status: "live",
  sort: "start",
  descending: true,
  ...over,
});

const names = (list: SprintDto[]) => list.map((s) => s.name);

describe("filterSortSprints", () => {
  it("hides completed sprints by default", () => {
    // A project running fortnightly sprints has 26 a year and they only accumulate. Showing them
    // by default buries the two or three that are live.
    const list = [
      sprint({ id: 1, name: "Current", isActive: true, status: SprintStatus.Active }),
      sprint({ id: 2, name: "Next" }),
      sprint({ id: 3, name: "Old", status: SprintStatus.Completed }),
    ];

    expect(names(filterSortSprints(list, opts()))).toEqual(["Current", "Next"]);
    expect(names(filterSortSprints(list, opts({ status: "any" })))).toHaveLength(3);
    expect(names(filterSortSprints(list, opts({ status: "completed" })))).toEqual(["Old"]);
  });

  it("separates active from merely planned", () => {
    const list = [
      sprint({ id: 1, name: "Running", isActive: true, status: SprintStatus.Active }),
      sprint({ id: 2, name: "Upcoming" }),
    ];

    expect(names(filterSortSprints(list, opts({ status: "active" })))).toEqual(["Running"]);
    expect(names(filterSortSprints(list, opts({ status: "planned" })))).toEqual(["Upcoming"]);
  });

  it("searches the name and the goal", () => {
    const list = [
      sprint({ id: 1, name: "Sprint 27", goal: "Harden the auth flow" }),
      sprint({ id: 2, name: "Auth cleanup" }),
      sprint({ id: 3, name: "Sprint 28", goal: "Reporting" }),
    ];

    expect(names(filterSortSprints(list, opts({ search: "auth" })))).toEqual(
      expect.arrayContaining(["Sprint 27", "Auth cleanup"]),
    );
    expect(filterSortSprints(list, opts({ search: "auth" }))).toHaveLength(2);
  });

  it("sorts dateless sprints LAST whichever way the sort runs", () => {
    // The bug in the page this replaces: it ranked only the three status buckets and let the API's
    // order decide the rest, so a dateless sprint landed wherever the database felt like.
    const list = [
      sprint({ id: 1, name: "Undated" }),
      sprint({ id: 2, name: "Early", startDate: "2026-01-01T00:00:00Z" }),
      sprint({ id: 3, name: "Late", startDate: "2026-06-01T00:00:00Z" }),
    ];

    expect(names(filterSortSprints(list, opts({ descending: true })))).toEqual(["Late", "Early", "Undated"]);
    expect(names(filterSortSprints(list, opts({ descending: false })))).toEqual(["Early", "Late", "Undated"]);
  });

  it("orders by name, progress and item count", () => {
    const list = [
      sprint({ id: 1, name: "B", itemCount: 10, totalPoints: 10, donePoints: 1 }),
      sprint({ id: 2, name: "A", itemCount: 2, totalPoints: 10, donePoints: 9 }),
    ];

    expect(names(filterSortSprints(list, opts({ sort: "name", descending: false })))).toEqual(["A", "B"]);
    expect(names(filterSortSprints(list, opts({ sort: "progress", descending: true })))).toEqual(["A", "B"]);
    expect(names(filterSortSprints(list, opts({ sort: "items", descending: true })))).toEqual(["B", "A"]);
  });

  it("filters to sprints ending this month", () => {
    const now = new Date();
    const thisMonth = new Date(now.getFullYear(), now.getMonth(), 15).toISOString();
    const nextYear = new Date(now.getFullYear() + 1, now.getMonth(), 15).toISOString();
    const list = [
      sprint({ id: 1, name: "Landing", endDate: thisMonth }),
      sprint({ id: 2, name: "Far off", endDate: nextYear }),
      sprint({ id: 3, name: "Undated" }),
    ];

    expect(names(filterSortSprints(list, opts({ endingThisMonth: true })))).toEqual(["Landing"]);
  });

  it("is stable for equal rows", () => {
    const list = [sprint({ id: 2, name: "Two" }), sprint({ id: 1, name: "One" })];
    // Same sort key (both dateless) — the id tiebreak keeps the order fixed between renders.
    expect(names(filterSortSprints(list, opts()))).toEqual(["One", "Two"]);
  });
});

describe("sprintProgress", () => {
  it("prefers the captured scope of a completed sprint", () => {
    const s = sprint({ id: 1, name: "Done", committedPoints: 40, totalPoints: 10, donePoints: 20 });
    expect(sprintProgress(s, "points")).toBeCloseTo(0.5);
  });

  it("falls back to the live sum when the captured scope is zero", () => {
    // `||` not `??` on purpose: sprints completed while points were being wiped captured 0, and
    // reading that as an empty sprint would show a permanently full bar over nothing.
    const s = sprint({ id: 1, name: "Healed", committedPoints: 0, totalPoints: 10, donePoints: 5 });
    expect(sprintProgress(s, "points")).toBeCloseTo(0.5);
  });

  it("counts items rather than points in the tasks measure", () => {
    const s = sprint({ id: 1, name: "S", itemCount: 4, doneItemCount: 3, totalPoints: 99, donePoints: 0 });
    expect(sprintProgress(s, "tasks")).toBeCloseTo(0.75);
  });

  it("is zero rather than NaN for an empty sprint", () => {
    expect(sprintProgress(sprint({ id: 1, name: "Empty" }), "points")).toBe(0);
    expect(sprintProgress(sprint({ id: 1, name: "Empty" }), "tasks")).toBe(0);
  });
});
