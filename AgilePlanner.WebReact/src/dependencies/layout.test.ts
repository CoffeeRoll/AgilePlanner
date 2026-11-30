import { describe, expect, it } from "vitest";
import { flowLayout, laneLayout, NODE_WIDTH } from "./layout";
import type { DependencyCardDto, DependencySprintDto } from "../types";

const card = (id: number, over: Partial<DependencyCardDto> = {}): DependencyCardDto => ({
  id,
  projectId: 1,
  ref: `CHK-${id}`,
  title: `Card ${id}`,
  cardTypeId: 0,
  typeName: "Task",
  typeNameKey: null,
  typeColor: "#1976d2",
  levelRank: 0,
  isDone: false,
  sprintId: null,
  startDate: null,
  dueDate: null,
  parentId: null,
  parentTitle: null,
  assignedUserId: null,
  assignedUserName: null,
  storyPoints: null,
  inScope: true,
  listed: false,
  hiddenLinks: 0,
  ...over,
});

const sprint = (id: number, ordinal: number, over: Partial<DependencySprintDto> = {}): DependencySprintDto => ({
  id,
  projectId: 1,
  projectKey: "CHK",
  name: `Sprint ${id}`,
  startDate: null,
  endDate: null,
  status: 0,
  ordinal,
  ...over,
});

describe("the flow layout", () => {
  it("puts a card to the right of everything it waits on", () => {
    const positions = flowLayout(["1", "2", "3"], [
      { source: "1", target: "2", order: true },
      { source: "2", target: "3", order: true },
    ]);
    expect(positions.get("1")!.x).toBeLessThan(positions.get("2")!.x);
    expect(positions.get("2")!.x).toBeLessThan(positions.get("3")!.x);
  });

  it("does not let a link with no order push ordered cards apart", () => {
    const positions = flowLayout(["1", "2", "3", "4"], [
      { source: "1", target: "2", order: true },
      { source: "3", target: "4", order: true },
      { source: "1", target: "4", order: false },
    ]);
    expect(positions.get("1")!.x).toBe(positions.get("3")!.x);
    expect(positions.get("2")!.x).toBe(positions.get("4")!.x);
  });

  it("puts a card with only a link that sets no order beside the card it relates to", () => {
    const positions = flowLayout(["1", "2", "3", "4"], [
      { source: "1", target: "2", order: true },
      { source: "2", target: "3", order: true },
      { source: "3", target: "4", order: false },
    ]);
    expect(positions.get("4")!.x).toBeGreaterThan(positions.get("3")!.x);
    expect(positions.get("4")!.x - positions.get("3")!.x).toBeLessThan(2 * NODE_WIDTH);
  });

  it("survives a loop", () => {
    const positions = flowLayout(["1", "2"], [
      { source: "1", target: "2", order: true },
      { source: "2", target: "1", order: true },
    ]);
    expect(positions.size).toBe(2);
  });
});

describe("the sprint lanes layout", () => {
  const sprints = [
    sprint(14, 0, { status: 2 }),
    sprint(15, 1, { status: 1, startDate: "2026-12-07", endDate: "2026-12-20" }),
    sprint(16, 2, { startDate: "2026-12-21", endDate: "2027-01-03" }),
    sprint(90, 0, { projectId: 2, projectKey: "PAY", startDate: "2026-12-22", endDate: "2027-01-04" }),
  ];

  it("lays lanes out in sprint order and puts each card in its own", () => {
    const cards = [
      card(9, { sprintId: 14, isDone: true }),
      card(12, { sprintId: 15 }),
      card(21, { sprintId: 16 }),
      card(30),
      card(40, { projectId: 2, sprintId: 90, inScope: false }),
      card(41, { projectId: 2, inScope: false }),
    ];
    const { positions, lanes } = laneLayout(cards, sprints, 1, []);

    expect(lanes.map((l) => l.key)).toEqual(["earlier", "sprint:15", "sprint:16", "backlog", "elsewhere"]);
    const laneAt = (id: number) => lanes.find((l) => positions.get(String(id))!.x >= l.x && positions.get(String(id))!.x < l.x + l.width)!.key;
    expect(laneAt(9)).toBe("earlier");
    expect(laneAt(12)).toBe("sprint:15");
    expect(laneAt(21)).toBe("sprint:16");
    expect(laneAt(30)).toBe("backlog");
    // Another project's sprint lands in the lane whose dates hold its start.
    expect(laneAt(40)).toBe("sprint:16");
    // Another project's unplanned card cannot be placed.
    expect(laneAt(41)).toBe("elsewhere");
  });

  it("runs a chain inside a lane left to right", () => {
    const cards = [card(1, { sprintId: 15 }), card(2, { sprintId: 15 }), card(3, { sprintId: 15 })];
    const { positions, lanes } = laneLayout(cards, sprints, 1, [
      { source: "1", target: "2", order: true },
      { source: "2", target: "3", order: true },
    ]);
    expect(positions.get("2")!.x - positions.get("1")!.x).toBeGreaterThanOrEqual(NODE_WIDTH);
    expect(positions.get("3")!.x).toBeGreaterThan(positions.get("2")!.x);
    expect(lanes.find((l) => l.key === "sprint:15")!.width).toBeGreaterThan(3 * NODE_WIDTH);
  });

  it("keeps empty sprint and backlog lanes so there is somewhere to look", () => {
    const { lanes } = laneLayout([card(12, { sprintId: 15 })], sprints, 1, []);
    expect(lanes.map((l) => l.key)).toEqual(["sprint:15", "sprint:16", "backlog"]);
  });
});
