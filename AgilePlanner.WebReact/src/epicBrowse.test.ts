import { describe, expect, it } from "vitest";
import { CardType, type CardDto } from "./types";
import {
  childContainers,
  containerLevels,
  epicHealth,
  epicProgress,
  filterSortEpics,
  isEpicOverdue,
  type EpicBrowseOptions,
} from "./epicBrowse";

const epic = (over: Partial<CardDto> & { id: number; number: number; title: string }): CardDto => ({
  projectId: 1,
  projectKey: "AGP",
  tags: [],
  type: CardType.Epic,
  typeName: "Epic",
  typeColor: "#8e44ad",
  schedulable: false,
  timelineMarker: false,
  canContainChildren: true,
  state: "In Progress",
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

const opts = (over: Partial<EpicBrowseOptions> = {}): EpicBrowseOptions => ({
  search: "",
  status: "open",
  contents: "any",
  sort: "due",
  descending: false,
  ...over,
});

const titles = (list: CardDto[]) => list.map((e) => e.title);

const past = "2020-01-01T00:00:00Z";
const future = "2099-01-01T00:00:00Z";

describe("filterSortEpics", () => {
  it("hides closed epics by default", () => {
    const list = [
      epic({ id: 1, number: 1, title: "Live" }),
      epic({ id: 2, number: 2, title: "Finished", completedAt: "2026-02-01T00:00:00Z" }),
    ];

    expect(titles(filterSortEpics(list, opts()))).toEqual(["Live"]);
    expect(filterSortEpics(list, opts({ status: "any" }))).toHaveLength(2);
  });

  it("searches ref, title and description", () => {
    const list = [
      epic({ id: 1, number: 12, title: "Authentication" }),
      epic({ id: 2, number: 31, title: "Reporting", description: "auth-adjacent metrics" }),
      epic({ id: 3, number: 4, title: "Onboarding" }),
    ];

    expect(filterSortEpics(list, opts({ search: "auth" }))).toHaveLength(2);
    expect(titles(filterSortEpics(list, opts({ search: "AGP-4" })))).toEqual(["Onboarding"]);
  });

  it("finds empty epics and epics with work still to do", () => {
    const list = [
      epic({ id: 1, number: 1, title: "Empty" }),
      epic({ id: 2, number: 2, title: "In flight", itemCount: 4, doneItemCount: 1 }),
      epic({ id: 3, number: 3, title: "All done", itemCount: 3, doneItemCount: 3 }),
    ];

    expect(titles(filterSortEpics(list, opts({ contents: "empty" })))).toEqual(["Empty"]);
    // "Has open work" means work still to do - not merely "is non-empty".
    expect(titles(filterSortEpics(list, opts({ contents: "work" })))).toEqual(["In flight"]);
  });

  it("sorts undated epics LAST whichever way the sort runs", () => {
    const list = [
      epic({ id: 1, number: 1, title: "Undated" }),
      epic({ id: 2, number: 2, title: "Soon", dueDate: "2026-01-01T00:00:00Z" }),
      epic({ id: 3, number: 3, title: "Later", dueDate: "2026-06-01T00:00:00Z" }),
    ];

    expect(titles(filterSortEpics(list, opts({ descending: false })))).toEqual(["Soon", "Later", "Undated"]);
    expect(titles(filterSortEpics(list, opts({ descending: true })))).toEqual(["Later", "Soon", "Undated"]);
  });

  it("orders by ref, progress and item count", () => {
    const list = [
      epic({ id: 1, number: 9, title: "Nine", itemCount: 1, totalPoints: 10, donePoints: 9 }),
      epic({ id: 2, number: 2, title: "Two", itemCount: 8, totalPoints: 10, donePoints: 1 }),
    ];

    expect(titles(filterSortEpics(list, opts({ sort: "ref", descending: false })))).toEqual(["Two", "Nine"]);
    expect(titles(filterSortEpics(list, opts({ sort: "progress", descending: true })))).toEqual(["Nine", "Two"]);
    expect(titles(filterSortEpics(list, opts({ sort: "items", descending: true })))).toEqual(["Two", "Nine"]);
  });

  it("filters to overdue epics", () => {
    const list = [
      epic({ id: 1, number: 1, title: "Late", dueDate: past }),
      epic({ id: 2, number: 2, title: "Fine", dueDate: future }),
    ];

    expect(titles(filterSortEpics(list, opts({ overdueOnly: true })))).toEqual(["Late"]);
  });
});

describe("isEpicOverdue", () => {
  it("is late when past due and unfinished", () => {
    expect(isEpicOverdue(epic({ id: 1, number: 1, title: "x", dueDate: past }))).toBe(true);
  });

  it("is not late once closed, however far past due", () => {
    expect(
      isEpicOverdue(epic({ id: 1, number: 1, title: "x", dueDate: past, completedAt: past })),
    ).toBe(false);
  });

  it("is not late when all its work is done", () => {
    // An epic whose work is finished isn't late just because nobody clicked close on it.
    expect(
      isEpicOverdue(epic({ id: 1, number: 1, title: "x", dueDate: past, totalPoints: 8, donePoints: 8 })),
    ).toBe(false);
  });

  it("is not late without a due date", () => {
    expect(isEpicOverdue(epic({ id: 1, number: 1, title: "x" }))).toBe(false);
  });
});

describe("epicProgress", () => {
  it("is zero rather than NaN for an empty epic", () => {
    expect(epicProgress(epic({ id: 1, number: 1, title: "x" }), "points")).toBe(0);
  });

  it("counts items in the tasks measure", () => {
    const e = epic({ id: 1, number: 1, title: "x", itemCount: 4, doneItemCount: 1, totalPoints: 0 });
    expect(epicProgress(e, "tasks")).toBeCloseTo(0.25);
  });
});

describe("epicHealth", () => {
  it("counts from the full set so the strip keeps telling the truth under a filter", () => {
    const list = [
      epic({ id: 1, number: 1, title: "Open" }),
      epic({ id: 2, number: 2, title: "Late", dueDate: past }),
      epic({ id: 3, number: 3, title: "Closed", completedAt: past }),
      epic({ id: 4, number: 4, title: "Empty" }),
    ];

    expect(epicHealth(list)).toEqual({ total: 4, open: 3, overdue: 1, empty: 4 });
  });
});

describe("levels", () => {
  const list = [
    epic({ id: 1, number: 1, title: "Checkout", levelRank: 2 }),
    epic({ id: 2, number: 2, title: "Saved cards", levelRank: 1, parentId: 1 }),
    epic({ id: 3, number: 3, title: "Express pay", levelRank: 1, parentId: 1 }),
    epic({ id: 4, number: 4, title: "Reporting", levelRank: 2 }),
  ];

  it("filters to one level, or shows every level", () => {
    expect(titles(filterSortEpics(list, opts({ level: 1 })))).toEqual(["Saved cards", "Express pay"]);
    expect(filterSortEpics(list, opts({ level: "any" }))).toHaveLength(4);
  });

  it("lists the levels the containers sit on, lowest first", () => {
    expect(containerLevels(list)).toEqual([1, 2]);
  });

  it("finds the containers directly inside one", () => {
    expect(titles(childContainers(list, 1))).toEqual(["Saved cards", "Express pay"]);
    expect(childContainers(list, 2)).toEqual([]);
  });
});
