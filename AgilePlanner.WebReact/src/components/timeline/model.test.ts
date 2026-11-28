import { describe, expect, it } from "vitest";
import { CardType, type ProgramChildDto, type ProgramTimelineItemDto } from "../../types";
import { buildProgramTimeline, byStartDate, depthSteps, isOverdue, nest, outline, rollUpSpans, toTimelineItem } from "./model";

const PROGRAM_ID = 8;

let nextId = 1;
/** An item as the server sends it: a milestone is a marker, an epic and a program epic are bars on
 * their levels, and the older programEpicId names the parent when a test gives only that. */
function item(overrides: Partial<ProgramTimelineItemDto>): ProgramTimelineItemDto {
  const type = overrides.type ?? CardType.ProgramEpic;
  return {
    cardId: nextId++,
    projectId: PROGRAM_ID,
    projectKey: "APOL",
    number: nextId,
    title: "item",
    type,
    typeColor: "#5E35B1",
    doneTasks: 0,
    totalTasks: 0,
    completed: false,
    timelineMarker: type === CardType.Milestone,
    levelRank: type === CardType.Milestone ? null : type === CardType.Epic ? 2 : 3,
    ...overrides,
    parentId: overrides.parentId ?? overrides.programEpicId ?? null,
  };
}

const child: ProgramChildDto = { projectId: 9, name: "Lander", key: "LAND", isProgram: false };

describe("byStartDate", () => {
  const sorted = (dates: (string | null | undefined)[]) =>
    dates.map((startDate, i) => ({ id: i, startDate })).sort(byStartDate).map((x) => x.id);

  it("orders earliest start first", () => {
    expect(sorted(["2026-03-01", "2026-01-15", "2026-02-10"])).toEqual([1, 2, 0]);
  });

  it("sinks undated items to the bottom, whether null or missing", () => {
    expect(sorted([null, "2026-05-01", undefined])).toEqual([1, 0, 2]);
  });

  it("keeps the incoming order for equal starts", () => {
    expect(sorted(["2026-04-01", "2026-04-01", "2026-04-01"])).toEqual([0, 1, 2]);
  });

  it("compares full ISO timestamps by day as well", () => {
    expect(sorted(["2026-09-01T00:00:00Z", "2026-08-01T00:00:00Z"])).toEqual([1, 0]);
  });
});

describe("buildProgramTimeline", () => {
  it("groups own Program Epics with their parented child epics, sorted by start", () => {
    const pe1 = item({ cardId: 100, startDate: "2026-09-01T00:00:00Z" });
    const pe2 = item({ cardId: 101, startDate: "2026-08-01T00:00:00Z" });
    const epicA = item({ cardId: 200, projectId: 9, projectKey: "LAND", type: CardType.Epic, programEpicId: 100 });
    const epicB = item({ cardId: 201, projectId: 9, projectKey: "LAND", type: CardType.Epic, programEpicId: 101 });

    const m = buildProgramTimeline([pe1, pe2, epicA, epicB], [child], PROGRAM_ID);

    // pe2 starts earlier -> first group; each child lands under its parent.
    expect(m.groups.map((g) => g.item.id)).toEqual([101, 100]);
    expect(m.groups[0].children.map((c) => c.id)).toEqual([201]);
    expect(m.groups[1].children.map((c) => c.id)).toEqual([200]);
    expect(m.loose).toEqual([]);
  });

  it("keeps unparented and dangling child epics visible in the loose section", () => {
    const pe = item({ cardId: 100 });
    const unparented = item({ cardId: 200, projectId: 9, type: CardType.Epic, programEpicId: null });
    const dangling = item({ cardId: 201, projectId: 9, type: CardType.Epic, programEpicId: 999 });

    const m = buildProgramTimeline([pe, unparented, dangling], [child], PROGRAM_ID);

    expect(m.groups[0].children).toEqual([]);
    expect(m.loose.map((c) => c.id).sort()).toEqual([200, 201]);
  });

  it("splits milestones: own on the main lane, each child's on its own sub-lane", () => {
    const own = item({ cardId: 300, type: CardType.Milestone });
    const childMs = item({ cardId: 301, projectId: 9, projectKey: "LAND", type: CardType.Milestone });

    const m = buildProgramTimeline([own, childMs], [child], PROGRAM_ID);

    expect(m.milestones.map((x) => x.id)).toEqual([300]);
    expect(m.milestoneSubLanes).toHaveLength(1);
    expect(m.milestoneSubLanes[0].label).toBe("LAND · Lander");
    expect(m.milestoneSubLanes[0].items.map((x) => x.id)).toEqual([301]);
  });

  it("gives every direct child a sub-lane even with no milestones", () => {
    const m = buildProgramTimeline([], [child], PROGRAM_ID);
    expect(m.milestoneSubLanes).toHaveLength(1);
    expect(m.milestoneSubLanes[0].items).toEqual([]);
  });

  it("offers epic-level child items as assign candidates, never milestones or own epics", () => {
    const pe = item({ cardId: 100 });
    const epic = item({ cardId: 200, projectId: 9, type: CardType.Epic });
    const childProgramEpic = item({ cardId: 201, projectId: 9, type: CardType.ProgramEpic });
    const milestone = item({ cardId: 300, projectId: 9, type: CardType.Milestone });

    const m = buildProgramTimeline([pe, epic, childProgramEpic, milestone], [child], PROGRAM_ID);

    expect(m.candidates.map((c) => c.cardId).sort()).toEqual([200, 201]);
  });
});

describe("toTimelineItem", () => {
  it("carries progress for epic-level items but not milestones", () => {
    const epic = toTimelineItem(item({ type: CardType.Epic, doneTasks: 1, totalTasks: 3 }));
    expect(epic.progress).toEqual({ done: 1, total: 3 });

    const milestone = toTimelineItem(item({ type: CardType.Milestone, doneTasks: 1, totalTasks: 3 }));
    expect(milestone.progress).toBeUndefined();
  });
});

describe("isOverdue", () => {
  const today = new Date(2026, 6, 17); // Jul 17 local

  const at = (due: string, extra: Partial<ProgramTimelineItemDto> = {}) =>
    toTimelineItem(item({ type: CardType.Epic, dueDate: due, ...extra }));

  it("is past due and incomplete", () => {
    expect(isOverdue(at("2026-07-16T00:00:00Z"), today)).toBe(true);
    expect(isOverdue(at("2026-07-17T00:00:00Z"), today)).toBe(false); // due today
    expect(isOverdue(at("2026-07-18T00:00:00Z"), today)).toBe(false);
  });

  it("never fires for closed or fully-done items", () => {
    expect(isOverdue(at("2026-07-01T00:00:00Z", { completed: true }), today)).toBe(false);
    expect(isOverdue(at("2026-07-01T00:00:00Z", { doneTasks: 2, totalTasks: 2 }), today)).toBe(false);
    // Partially done stays overdue.
    expect(isOverdue(at("2026-07-01T00:00:00Z", { doneTasks: 1, totalTasks: 2 }), today)).toBe(true);
  });

  it("undated items are never overdue", () => {
    expect(isOverdue(toTimelineItem(item({ type: CardType.Epic })), today)).toBe(false);
  });
});

describe("nest", () => {
  type Row = { id: number; parent?: number | null; container: boolean };
  const rows: Row[] = [
    { id: 1, container: true }, // epic
    { id: 2, parent: 1, container: true }, // feature in it
    { id: 3, parent: 2, container: false }, // story in the feature
    { id: 4, parent: 1, container: false }, // story straight in the epic
    { id: 5, container: false }, // in nothing
    { id: 6, parent: 99, container: false }, // its container is not on the timeline
  ];
  const nested = nest(rows, (r) => r.id, (r) => r.parent, (r) => r.container);

  it("puts each top container's tree under it, each row at its depth", () => {
    expect(nested.groups.map((g) => g.root.id)).toEqual([1]);
    expect(nested.groups[0].descendants.map((d) => [d.item.id, d.depth])).toEqual([[2, 1], [3, 2], [4, 1]]);
  });

  it("leaves work in no container on the timeline loose", () => {
    expect(nested.loose.map((r) => r.id)).toEqual([5, 6]);
  });
});

describe("outline", () => {
  // An epic's group: two features, the first holding two stories and the second one.
  const rows = [
    { id: 1, depth: 1 }, // Feature A
    { id: 2, depth: 2 }, //   Story
    { id: 3, depth: 2 }, //   Story
    { id: 4, depth: 1 }, // Feature B
    { id: 5, depth: 2 }, //   Story
    { id: 6, depth: 1 }, // Story straight in the epic
  ];
  const shown = (collapsed: number[]) => outline(rows, new Set(collapsed)).filter((r) => r.visible).map((r) => r.item.id);

  it("shows every row while nothing is collapsed, and knows which rows hold others", () => {
    expect(shown([])).toEqual([1, 2, 3, 4, 5, 6]);
    expect(outline(rows, new Set()).filter((r) => r.hasChildren).map((r) => r.item.id)).toEqual([1, 4]);
  });

  it("hides what is under a collapsed container and nothing else", () => {
    expect(shown([1])).toEqual([1, 4, 5, 6]);
    expect(shown([4])).toEqual([1, 2, 3, 4, 6]);
  });

  /** A container collapsed inside a collapsed one stays collapsed when its parent opens again. */
  it("keeps a deeper container's state while a shallower one hides it", () => {
    const deep = [{ id: 1, depth: 1 }, { id: 2, depth: 2 }, { id: 3, depth: 3 }];
    const visible = (collapsed: number[]) => outline(deep, new Set(collapsed)).filter((r) => r.visible).map((r) => r.item.id);

    expect(visible([1, 2])).toEqual([1]);
    expect(visible([2])).toEqual([1, 2]);
  });
});

describe("depthSteps", () => {
  // Two epics (rank 2), one holding a feature (rank 1) that holds work.
  const containers = [
    { id: 1, level: 2 },
    { id: 2, level: 2 },
    { id: 3, level: 1 },
  ];

  it("steps from the top containers alone down to the work", () => {
    const steps = depthSteps(containers);

    expect(steps.map((s) => s.rank)).toEqual([2, 1, 0]);
    expect(steps.map((s) => [...s.collapsed])).toEqual([[1, 2, 3], [3], []]);
  });

  it("offers nothing when nothing can be collapsed", () => {
    expect(depthSteps([])).toEqual([]);
  });
});

describe("rollUpSpans", () => {
  interface Row { id: number; parent?: number; start?: string; due?: string; open?: boolean }
  const spans = (rows: Row[]) =>
    rollUpSpans(rows, (r) => r.id, (r) => r.parent, (r) => ({ start: r.start, due: r.due }), (r) => r.open !== false);

  it("spans the dated work under a container at any depth, and its features' own dates", () => {
    const result = spans([
      { id: 1 },
      { id: 2, parent: 1, start: "2026-11-10", due: "2026-11-20" },
      { id: 3, parent: 2, start: "2026-11-05T00:00:00Z", due: "2026-11-08" },
      { id: 4, parent: 2, due: "2026-11-30" },
    ]);

    expect(result.get(1)).toEqual({ start: "2026-11-05", due: "2026-11-30" });
    expect(result.get(2)).toEqual({ start: "2026-11-05", due: "2026-11-30" });
    expect(result.has(3)).toBe(false);
  });

  it("leaves out what does not count, and containers with nothing dated", () => {
    const result = spans([{ id: 1 }, { id: 2, parent: 1, start: "2026-11-01", due: "2026-11-02", open: false }, { id: 3, parent: 1 }]);

    expect(result.has(1)).toBe(false);
  });
});
