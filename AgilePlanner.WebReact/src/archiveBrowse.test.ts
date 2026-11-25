import { describe, expect, it } from "vitest";
import { CardType, type CardDto } from "./types";
import {
  archiveFacets,
  archiveHealth,
  archivedAt,
  emptyArchiveOptions,
  filterSortArchive,
  isFiltering,
  type ArchiveBrowseOptions,
} from "./archiveBrowse";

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
  state: "Closed",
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

const opts = (over: Partial<ArchiveBrowseOptions> = {}): ArchiveBrowseOptions => ({
  ...emptyArchiveOptions,
  ...over,
});

const titles = (list: CardDto[]) => list.map((c) => c.title);

/** Relative to now, so the month/quarter/year buckets don't rot as the calendar moves. */
const daysAgo = (n: number) => new Date(Date.now() - n * 86_400_000).toISOString();

describe("archivedAt", () => {
  it("prefers the deletion date, falling back to completion", () => {
    // The two tabs ask "when did this leave the board"; which field carries it depends on how.
    // A card can be closed AND then deleted - the deletion is the more recent departure.
    const deleted = "2026-03-01T00:00:00Z";
    const completed = "2026-01-01T00:00:00Z";

    expect(archivedAt(card({ id: 1, number: 1, title: "x", deletedAt: deleted, completedAt: completed })))
      .toBe(deleted);
    expect(archivedAt(card({ id: 1, number: 1, title: "x", completedAt: completed }))).toBe(completed);
    expect(archivedAt(card({ id: 1, number: 1, title: "x" }))).toBeNull();
  });
});

describe("filterSortArchive", () => {
  it("searches ref and title", () => {
    const list = [
      card({ id: 1, number: 142, title: "Rotate signing keys" }),
      card({ id: 2, number: 151, title: "Session drops" }),
    ];
    expect(titles(filterSortArchive(list, opts({ search: "rotate" })))).toEqual(["Rotate signing keys"]);
    expect(titles(filterSortArchive(list, opts({ search: "AGP-151" })))).toEqual(["Session drops"]);
  });

  it("filters by type and assignee", () => {
    const list = [
      card({ id: 1, number: 1, title: "A", assignedUserName: "alice" }),
      card({ id: 2, number: 2, title: "B", type: CardType.Bug, typeName: "Bug" }),
    ];
    expect(titles(filterSortArchive(list, opts({ type: String(CardType.Bug) })))).toEqual(["B"]);
    expect(titles(filterSortArchive(list, opts({ assignee: "alice" })))).toEqual(["A"]);
  });

  it("finds work that was never in a sprint", () => {
    // Where ad-hoc fixes and support tasks have been accumulating unseen.
    const list = [
      card({ id: 1, number: 1, title: "Sprint work", sprintId: 27, completedAt: daysAgo(2) }),
      card({ id: 2, number: 2, title: "Ad-hoc fix", completedAt: daysAgo(2) }),
    ];
    expect(titles(filterSortArchive(list, opts({ neverInSprint: true })))).toEqual(["Ad-hoc fix"]);
  });

  it("filters by when it left the board", () => {
    const list = [
      card({ id: 1, number: 1, title: "Recent", completedAt: daysAgo(3) }),
      card({ id: 2, number: 2, title: "Older", completedAt: daysAgo(60) }),
      card({ id: 3, number: 3, title: "Ancient", completedAt: daysAgo(500) }),
    ];

    expect(titles(filterSortArchive(list, opts({ when: "month" })))).toEqual(["Recent"]);
    expect(titles(filterSortArchive(list, opts({ when: "quarter" })))).toEqual(["Recent", "Older"]);
    expect(filterSortArchive(list, opts({ when: "year" }))).toHaveLength(2);
    expect(filterSortArchive(list, opts({ when: "any" }))).toHaveLength(3);
  });

  it("excludes undated rows from a time window rather than assuming a date", () => {
    const list = [card({ id: 1, number: 1, title: "No date" })];
    expect(filterSortArchive(list, opts({ when: "year" }))).toHaveLength(0);
    expect(filterSortArchive(list, opts({ when: "any" }))).toHaveLength(1);
  });

  it("sorts undated rows LAST whichever way the sort runs", () => {
    const list = [
      card({ id: 1, number: 1, title: "Undated" }),
      card({ id: 2, number: 2, title: "Older", completedAt: daysAgo(40) }),
      card({ id: 3, number: 3, title: "Newer", completedAt: daysAgo(2) }),
    ];

    expect(titles(filterSortArchive(list, opts({ descending: true })))).toEqual(["Newer", "Older", "Undated"]);
    expect(titles(filterSortArchive(list, opts({ descending: false })))).toEqual(["Older", "Newer", "Undated"]);
  });

  it("sorts by ref, title, points and assignee", () => {
    const list = [
      card({ id: 1, number: 9, title: "Nine", storyPoints: 1, assignedUserName: "bob" }),
      card({ id: 2, number: 2, title: "Two", storyPoints: 8 }),
    ];
    expect(titles(filterSortArchive(list, opts({ sort: "ref", descending: false })))).toEqual(["Two", "Nine"]);
    expect(titles(filterSortArchive(list, opts({ sort: "title", descending: false })))).toEqual(["Nine", "Two"]);
    expect(titles(filterSortArchive(list, opts({ sort: "points", descending: true })))).toEqual(["Two", "Nine"]);
    // Unassigned last, ascending.
    expect(titles(filterSortArchive(list, opts({ sort: "assignee", descending: false })))).toEqual(["Nine", "Two"]);
  });

  it("does not mutate the input", () => {
    const list = [card({ id: 2, number: 2, title: "B" }), card({ id: 1, number: 1, title: "A" })];
    const original = [...list];
    filterSortArchive(list, opts({ sort: "title" }));
    expect(list).toEqual(original);
  });
});

describe("isFiltering", () => {
  it("distinguishes an empty archive from an empty result", () => {
    expect(isFiltering(emptyArchiveOptions)).toBe(false);
    expect(isFiltering(opts({ search: "  " }))).toBe(false);
    expect(isFiltering(opts({ when: "month" }))).toBe(true);
    expect(isFiltering(opts({ neverInSprint: true }))).toBe(true);
  });
});

describe("archiveHealth", () => {
  it("counts from the full set so the strip survives a filter", () => {
    const list = [
      card({ id: 1, number: 1, title: "Recent sprint work", sprintId: 27, completedAt: daysAgo(3) }),
      card({ id: 2, number: 2, title: "Old ad-hoc", completedAt: daysAgo(200) }),
      card({ id: 3, number: 3, title: "Undated ad-hoc" }),
    ];

    expect(archiveHealth(list)).toEqual({ total: 3, recent: 1, neverInSprint: 2 });
  });
});

describe("archiveFacets", () => {
  it("offers only values actually present", () => {
    const list = [
      card({ id: 1, number: 1, title: "A", assignedUserName: "alice" }),
      card({ id: 2, number: 2, title: "B", type: CardType.Bug, typeName: "Bug" }),
    ];
    const facets = archiveFacets(list);
    expect(facets.assignees).toEqual(["alice"]);
    expect(facets.types.map((t) => t.name)).toEqual(["Bug", "Task"]);
  });
});
