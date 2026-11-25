import { afterAll, describe, expect, it } from "vitest";
import { buildBurn, completedAmount, sprintTotal } from "./reports";
import type { CardDto, SprintDto, SprintScopeEventDto } from "./types";

// West of UTC, where a calendar day read as an instant shows the day before. Set before anything
// formats; components/timeline/dates.test.ts says why.
const zone = process.env.TZ;
process.env.TZ = "America/New_York";
afterAll(() => {
  if (zone === undefined) delete process.env.TZ;
  else process.env.TZ = zone;
});

const sprint = (over: Partial<SprintDto> = {}): SprintDto =>
  (({
    id: 1,
    projectId: 1,
    name: "S1",
    isActive: true,
    status: 1,
    startDate: "2026-07-01T00:00:00Z",
    endDate: "2026-07-05T00:00:00Z",
    ...over
  }) as SprintDto);

let nextId = 1;
const card = (over: Partial<CardDto> = {}): CardDto =>
  (({
    id: nextId++,
    projectId: 1,
    number: nextId,
    projectKey: "T",
    title: "c",
    type: 0,
    state: "New",
    tags: [],
    isFlagged: false,
    isBlocked: false,
    commentCount: 0,
    checklistDone: 0,
    checklistTotal: 0,
    plannable: false,
    createdAt: "2026-06-01T00:00:00Z",
    updatedAt: "2026-06-01T00:00:00Z",
    createdByName: "t",
    ...over
  }) as CardDto);

describe("sprintTotal / completedAmount", () => {
  it("sums points, or counts tasks, by measure", () => {
    const cards = [card({ storyPoints: 3 }), card({ storyPoints: 5, completedAt: "2026-07-02T10:00:00Z" })];
    expect(sprintTotal(sprint(), cards, "points")).toBe(8);
    expect(sprintTotal(sprint(), cards, "tasks")).toBe(2);
    expect(completedAmount(cards, "points")).toBe(5);
    expect(completedAmount(cards, "tasks")).toBe(1);
  });

  it("prefers the captured committed points, falling back to the live sum when zero", () => {
    const cards = [card({ storyPoints: 3 })];
    expect(sprintTotal(sprint({ committedPoints: 10 }), cards, "points")).toBe(10);
    expect(sprintTotal(sprint({ committedPoints: 0 }), cards, "points")).toBe(3);
  });
});

describe("buildBurn", () => {
  it("returns null without sprint dates", () => {
    expect(buildBurn(sprint({ startDate: null, endDate: null }), [], "points")).toBeNull();
  });

  it("burns down as cards complete and ends the ideal line at zero", () => {
    const cards = [
      card({ storyPoints: 4, completedAt: "2026-07-02T10:00:00Z" }),
      card({ storyPoints: 4 }),
    ];
    const burn = buildBurn(sprint(), cards, "points")!;
    expect(burn.labels).toHaveLength(5);
    expect(burn.total).toBe(8);
    expect(burn.remaining[0]).toBe(8);
    expect(burn.remaining[2]).toBe(4); // after the July 2 completion
    expect(burn.ideal[burn.ideal.length - 1]).toBe(0);
  });

  it("raises the scope line when work is created mid-sprint", () => {
    const cards = [
      card({ storyPoints: 2 }), // created before the sprint -> counted from day one
      card({ storyPoints: 3, createdAt: "2026-07-03T09:00:00Z" }), // added mid-sprint
    ];
    const burn = buildBurn(sprint(), cards, "points")!;
    expect(burn.scope[0]).toBe(2);
    expect(burn.scope[3]).toBe(5);
    expect(burn.scope[burn.scope.length - 1]).toBe(5); // always ends at full scope
  });

  it("plots the sprint's own days west of UTC, not the day before each", () => {
    // Done at 11am New York time on the last day.
    const cards = [card({ storyPoints: 1, completedAt: "2026-07-05T15:00:00Z" })];
    const burn = buildBurn(sprint(), cards, "points")!;
    expect(burn.labels).toEqual(["Jul 1", "Jul 2", "Jul 3", "Jul 4", "Jul 5"]);
    expect(burn.remaining[4]).toBe(0);
  });
});

describe("buildBurn with recorded scope events", () => {
  // Timezone-proof fixtures: no-Z timestamps parse as LOCAL time, so the day buckets are
  // identical no matter where the test runs (Z-based instants shift across midnight in
  // negative-offset zones).
  const localSprint = () => sprint({ startDate: "2026-07-01T00:00:00", endDate: "2026-07-05T00:00:00" });

  let eventId = 1;
  const event = (over: Partial<SprintScopeEventDto>): SprintScopeEventDto => ({
    id: eventId++,
    sprintId: 1,
    cardId: 1,
    cardTitle: "c",
    added: true,
    occurredAt: "2026-07-03T12:00:00",
    ...over,
  });

  it("derives the exact scope line: baseline before events, steps on each event day", () => {
    // Card a (2 pts) was planned in before activation (no event); b (3 pts) added on Jul 3.
    const cards = [card({ storyPoints: 2 }), card({ storyPoints: 3 })];
    const events = [event({ storyPoints: 3, occurredAt: "2026-07-03T12:00:00" })];

    const burn = buildBurn(localSprint(), cards, "points", events)!;
    expect(burn.scope).toEqual([2, 2, 5, 5, 5]);
  });

  it("dips when work is removed, and add-then-remove nets to zero", () => {
    // Only a (2 pts) remains today; b (3 pts) entered on Jul 2 and left on Jul 4.
    const cards = [card({ storyPoints: 2 })];
    const events = [
      event({ storyPoints: 3, added: true, occurredAt: "2026-07-02T12:00:00" }),
      event({ storyPoints: 3, added: false, occurredAt: "2026-07-04T12:00:00" }),
    ];

    const burn = buildBurn(localSprint(), cards, "points", events)!;
    expect(burn.scope).toEqual([2, 5, 5, 2, 2]);
  });

  it("counts events as +/-1 in task measure regardless of points", () => {
    const cards = [card({ storyPoints: 2 }), card({ storyPoints: 8 })];
    const events = [event({ storyPoints: 8, occurredAt: "2026-07-04T12:00:00" })];

    const burn = buildBurn(localSprint(), cards, "tasks", events)!;
    expect(burn.scope).toEqual([1, 1, 1, 2, 2]);
  });

  it("folds out-of-window events into the last day so the line ends at today's scope", () => {
    const cards = [card({ storyPoints: 2 }), card({ storyPoints: 3 })];
    const events = [event({ storyPoints: 3, occurredAt: "2026-07-09T12:00:00" })]; // after sprint end

    const burn = buildBurn(localSprint(), cards, "points", events)!;
    expect(burn.scope[0]).toBe(2);
    expect(burn.scope[burn.scope.length - 1]).toBe(5);
  });
});
