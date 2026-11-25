import { describe, expect, it } from "vitest";
import { CardType, type CardDto } from "./types";
import {
  UNASSIGNED,
  emptyWorkItemFilter,
  filterSortWorkItems,
  groupWorkItems,
  isFiltering,
  workItemFacets,
  type WorkItemFilter,
} from "./workItemBrowse";

const card = (over: Partial<CardDto> & { id: number; number: number; title: string }): CardDto => ({
  projectId: 1,
  projectKey: "AGP",
  tags: [],
  type: CardType.Task,
  typeName: "Task",
  typeColor: "#607d8b",
  schedulable: true,
  timelineMarker: false,
  canContainChildren: false,
  state: "New",
  isFlagged: false,
  isBlocked: false,
  commentCount: 0,
  checklistDone: 0,
  checklistTotal: 0,
  plannable: false,
  version: 1,
  itemCount: 0,
  doneItemCount: 0,
  totalPoints: 0,
  donePoints: 0,
  createdAt: "2026-01-01T00:00:00Z",
  updatedAt: "2026-01-01T00:00:00Z",
  createdByName: "tester",
  ...over,
});

const filter = (over: Partial<WorkItemFilter> = {}): WorkItemFilter => ({
  ...emptyWorkItemFilter,
  ...over,
});

const titles = (list: CardDto[]) => list.map((c) => c.title);

describe("filterSortWorkItems", () => {
  const list = [
    card({ id: 1, number: 10, title: "Rotate keys", state: "In Progress", assignedUserName: "alice", storyPoints: 5, sortOrder: 2 }),
    card({ id: 2, number: 11, title: "Session drops", state: "New", assignedUserName: "bob", storyPoints: 3, sortOrder: 1 }),
    card({ id: 3, number: 12, title: "Audit login", state: "New", storyPoints: 8, sortOrder: 3, type: CardType.Bug, typeName: "Bug" }),
  ];

  it("searches ref and title", () => {
    expect(titles(filterSortWorkItems(list, filter({ search: "session" })))).toEqual(["Session drops"]);
    expect(titles(filterSortWorkItems(list, filter({ search: "AGP-12" })))).toEqual(["Audit login"]);
  });

  it("filters by state, type and assignee", () => {
    expect(filterSortWorkItems(list, filter({ state: "New" }))).toHaveLength(2);
    expect(titles(filterSortWorkItems(list, filter({ type: String(CardType.Bug) })))).toEqual(["Audit login"]);
    expect(titles(filterSortWorkItems(list, filter({ assignee: "alice" })))).toEqual(["Rotate keys"]);
  });

  it("treats unassigned as a real filter value, not as 'any'", () => {
    expect(titles(filterSortWorkItems(list, filter({ assignee: UNASSIGNED })))).toEqual(["Audit login"]);
  });

  it("defaults to the board's own ordering", () => {
    expect(titles(filterSortWorkItems(list, filter()))).toEqual(["Session drops", "Rotate keys", "Audit login"]);
  });

  it("sorts unassigned last by assignee, ascending", () => {
    // Unassigned is the absence of an answer, not the first one alphabetically.
    expect(titles(filterSortWorkItems(list, filter({ sort: "assignee" })))).toEqual([
      "Rotate keys",
      "Session drops",
      "Audit login",
    ]);
  });

  it("sorts by points, ref and title", () => {
    expect(titles(filterSortWorkItems(list, filter({ sort: "points", descending: true })))).toEqual([
      "Audit login",
      "Rotate keys",
      "Session drops",
    ]);
    expect(titles(filterSortWorkItems(list, filter({ sort: "ref" })))[0]).toBe("Rotate keys");
    expect(titles(filterSortWorkItems(list, filter({ sort: "title" })))[0]).toBe("Audit login");
  });

  it("puts unestimated items below zero-point ones", () => {
    const items = [
      card({ id: 1, number: 1, title: "None" }),
      card({ id: 2, number: 2, title: "Zero", storyPoints: 0 }),
    ];
    expect(titles(filterSortWorkItems(items, filter({ sort: "points" })))).toEqual(["None", "Zero"]);
  });

  it("does not mutate the input list", () => {
    const original = [...list];
    filterSortWorkItems(list, filter({ sort: "title" }));
    expect(list).toEqual(original);
  });
});

describe("isFiltering", () => {
  it("tells 'nothing here' apart from 'nothing MATCHED'", () => {
    expect(isFiltering(emptyWorkItemFilter)).toBe(false);
    expect(isFiltering(filter({ search: "  " }))).toBe(false);
    expect(isFiltering(filter({ state: "New" }))).toBe(true);
  });
});

describe("groupWorkItems", () => {
  const list = [
    card({ id: 1, number: 1, title: "A", state: "New", assignedUserName: "alice", sprintId: 27, epicId: 5 }),
    card({ id: 2, number: 2, title: "B", state: "Done", sprintId: 27 }),
    card({ id: 3, number: 3, title: "C", state: "New", assignedUserName: "bob" }),
  ];

  it("returns one unlabelled group when not grouping", () => {
    const groups = groupWorkItems(list, "none");
    expect(groups).toHaveLength(1);
    expect(groups[0].items).toHaveLength(3);
  });

  it("groups by state", () => {
    expect(groupWorkItems(list, "state").map((g) => g.label)).toEqual(["Done", "New"]);
  });

  it("puts the 'missing' group last", () => {
    // Unassigned / Backlog / No epic are the absence of a value - they should not lead the list.
    expect(groupWorkItems(list, "assignee").map((g) => g.label)).toEqual(["alice", "bob", "Unassigned"]);
    expect(groupWorkItems(list, "sprint").map((g) => g.label)).toEqual(["Sprint 27", "Backlog"]);
    expect(groupWorkItems(list, "epic").map((g) => g.label)).toEqual(["Epic 5", "No epic"]);
  });

  it("uses supplied names when it has them", () => {
    const groups = groupWorkItems(list, "sprint", { sprintName: (id) => `Iteration ${id}` });
    expect(groups[0].label).toBe("Iteration 27");
  });

  it("keeps every item exactly once", () => {
    const total = groupWorkItems(list, "assignee").reduce((n, g) => n + g.items.length, 0);
    expect(total).toBe(list.length);
  });
});

describe("workItemFacets", () => {
  it("offers only values that are actually present", () => {
    // A dropdown option that can only ever return nothing is noise.
    const list = [
      card({ id: 1, number: 1, title: "A", state: "New", assignedUserName: "alice" }),
      card({ id: 2, number: 2, title: "B", state: "Done", type: CardType.Bug, typeName: "Bug" }),
    ];
    const facets = workItemFacets(list);

    expect(facets.states).toEqual(["Done", "New"]);
    expect(facets.assignees).toEqual(["alice"]);
    expect(facets.types.map((t) => t.name)).toEqual(["Bug", "Task"]);
    expect(facets.hasUnassigned).toBe(true);
  });
});
