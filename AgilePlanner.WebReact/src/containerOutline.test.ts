import { describe, expect, it } from "vitest";
import { ancestorsOf, currentStep, outlineRows, outlineSteps, topContainers, type OutlineInput } from "./containerOutline";
import type { CardDto } from "./types";

// Epics are rank 2, features rank 1, work rank 0. `items` is work at any depth, as the server counts it.
const card = (id: number, levelRank: number, parentId: number | null = null, itemCount = 0) =>
  ({ id, number: id, levelRank, parentId, itemCount, title: `#${id}` }) as unknown as CardDto;

// Accounts (1) holds Login (2, with work) and Search (3, empty). Billing (4) holds work of its own.
// Export (5) is a feature in no epic.
const ACCOUNTS = card(1, 2, null, 2);
const LOGIN = card(2, 1, 1, 2);
const SEARCH = card(3, 1, 1, 0);
const BILLING = card(4, 2, null, 1);
const EXPORT = card(5, 1, null, 3);
const CONTAINERS = [ACCOUNTS, LOGIN, SEARCH, BILLING, EXPORT];
const STORY_A = card(12, 0, 2);
const STORY_B = card(13, 0, 2);

const rows = (over: Partial<OutlineInput> = {}) =>
  outlineRows({
    containers: CONTAINERS,
    sorted: CONTAINERS,
    matched: new Set(CONTAINERS.map((c) => c.id)),
    open: new Set(),
    workOf: () => [],
    ...over,
  });
const lines = (r: ReturnType<typeof rows>) =>
  r.map((row) =>
    row.kind === "loading"
      ? `${"  ".repeat(row.depth)}...`
      : row.kind === "add"
        ? `${"  ".repeat(row.depth)}+ ${row.card.id}`
        : `${"  ".repeat(row.depth)}${row.card.id}${row.kind === "container" && row.muted ? " (muted)" : ""}`,
  );

describe("topContainers", () => {
  it("are the containers in no container on this page", () => {
    const programEpicChild = card(6, 2, 99);
    expect(topContainers([...CONTAINERS, programEpicChild]).map((c) => c.id)).toEqual([1, 4, 5, 6]);
  });
});

describe("ancestorsOf", () => {
  it("finds every container above, and stops at a loop", () => {
    expect([...ancestorsOf([2], CONTAINERS)]).toEqual([1]);
    const loop = [card(7, 1, 8), card(8, 2, 7)];
    expect([...ancestorsOf([7], loop)].sort()).toEqual([7, 8]);
  });
});

describe("outlineRows", () => {
  it("shows the top rows closed, higher levels first", () => {
    expect(lines(rows())).toEqual(["1", "4", "5"]);
  });

  it("keeps the sort among siblings of one level", () => {
    expect(lines(rows({ sorted: [EXPORT, BILLING, SEARCH, LOGIN, ACCOUNTS] }))).toEqual(["4", "1", "5"]);
  });

  it("puts a container's containers before its own work", () => {
    const open = new Set([1, 2]);
    const workOf = (id: number) => (id === 2 ? [STORY_A, STORY_B] : []);
    expect(lines(rows({ open, workOf }))).toEqual(["1", "  2", "    12", "    13", "  3", "4", "5"]);
  });

  it("shows a loading row while an open container's work comes", () => {
    expect(lines(rows({ open: new Set([4]), workOf: () => undefined }))).toEqual(["1", "4", "  ...", "5"]);
  });

  it("asks for no work from a container whose work is all further down", () => {
    const asked: number[] = [];
    rows({ open: new Set([1]), workOf: (id) => (asked.push(id), []) });
    // Accounts' two items are Login's.
    expect(asked).toEqual([]);
  });

  it("does not open a container with nothing in it", () => {
    const r = rows({ open: new Set([1, 3]) });
    const search = r.find((row) => row.kind === "container" && row.card.id === 3);
    expect(search).toMatchObject({ hasChildren: false, open: false });
  });

  it("keeps the containers above a match, muted, and hides the rest", () => {
    const r = rows({ matched: new Set([2]), open: new Set([1]) });
    expect(lines(r)).toEqual(["1 (muted)", "  2"]);
  });

  it("opens the path to a match when asked, without remembering it", () => {
    const open = new Set<number>();
    const r = rows({ matched: new Set([2]), open, reveal: ancestorsOf([2], CONTAINERS) });
    expect(lines(r)).toEqual(["1 (muted)", "  2"]);
    expect(open.size).toBe(0);
  });

  it("opens an empty container, and ends each open one with a row to add to it, for an editor", () => {
    const r = rows({ open: new Set([1, 3]), adding: true });
    expect(lines(r)).toEqual(["1", "  2", "  3", "    + 3", "  + 1", "4", "5"]);
    expect(r.find((row) => row.kind === "container" && row.card.id === 3)).toMatchObject({ hasChildren: false, openable: true, open: true });
  });

  it("gives each row its depth and parent", () => {
    const r = rows({ open: new Set([1, 2]), workOf: () => [STORY_A] });
    expect(r.map((row) => [row.depth, row.parentId])).toEqual([
      [0, null],
      [1, 1],
      [2, 2],
      [1, 1],
      [0, null],
      [0, null],
    ]);
  });
});

describe("outlineSteps", () => {
  it("steps down one level at a time to the work", () => {
    const steps = outlineSteps(CONTAINERS);
    expect(steps.map((s) => [s.rank, [...s.open].sort()])).toEqual([
      [2, []],
      [1, [1, 4]],
      [0, [1, 2, 4, 5]],
    ]);
  });

  it("has none when nothing holds anything", () => {
    expect(outlineSteps([card(1, 2), card(2, 1)])).toEqual([]);
  });

  it("knows the step the open containers match, ignoring empty ones", () => {
    const steps = outlineSteps(CONTAINERS);
    expect(currentStep(steps, new Set())?.rank).toBe(2);
    expect(currentStep(steps, new Set([1, 4, 3]))?.rank).toBe(1);
    expect(currentStep(steps, new Set([1]))).toBeUndefined();
  });
});
