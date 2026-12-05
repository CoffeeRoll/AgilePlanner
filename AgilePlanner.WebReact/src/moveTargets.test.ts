import { describe, expect, it } from "vitest";
import { columnTargets, parentTargets, sprintTargets, type MoveTarget } from "./moveTargets";
import { CardType, type CardDto, type CardTypeDefinitionDto } from "./types";

/**
 * Where "Move to..." may send a card (Specs/MobileLayout.md D6).
 *
 * These matter because the list is the whole of moving on a phone. A place offered that the server
 * refuses is an error after a tap; a place left out is a move that cannot be made at all; a wrong
 * "already here" hides the one choice the reader wanted.
 */

const type = (over: Partial<CardTypeDefinitionDto> & { type: CardType; name: string }): CardTypeDefinitionDto => ({
  color: "#000000",
  kind: "WorkItem",
  isBuiltIn: false,
  schedulable: true,
  timelineMarker: false,
  canContainChildren: false,
  rollUpCompletion: false,
  level: 0,
  checklistBlocksClose: false,
  scope: "Project",
  plannable: false,
  childrenWithinDates: false,
  allowedChildTypeIds: [],
  isRetired: false,
  ...over,
});

const TASK = type({ type: CardType.Task, name: "Task" });
const STORY = type({ type: CardType.Story, name: "Story" });
const FEATURE = type({ type: CardType.Feature, name: "Feature", kind: "Container", canContainChildren: true, level: 1, plannable: true });
const EPIC = type({ type: CardType.Epic, name: "Epic", kind: "Container", canContainChildren: true, level: 2, plannable: true });
/** A container that takes stories only. */
const STORY_SET = type({
  type: 42 as CardType,
  name: "Story set",
  kind: "Container",
  canContainChildren: true,
  level: 1,
  allowedChildTypeIds: [STORY.type],
});
const TYPES = [TASK, STORY, FEATURE, EPIC, STORY_SET];
const typeOf = (c: CardDto) => TYPES.find((t) => t.type === c.type);

const card = (id: number, t: CardTypeDefinitionDto, over: Partial<CardDto> = {}): CardDto =>
  ({
    id,
    number: id,
    projectKey: "AP",
    title: `${t.name} ${id}`,
    type: t.type,
    levelRank: t.level,
    canContainChildren: t.canContainChildren,
    plannable: t.plannable,
    sprintId: null,
    parentId: null,
    ...over,
  }) as CardDto;

const labels = (targets: MoveTarget[]) => targets.map((t) => t.label);
const current = (targets: MoveTarget[]) => targets.filter((t) => t.current).map((t) => t.label);

describe("columnTargets", () => {
  const columns = [
    { id: 1, name: "To do" },
    { id: 2, name: "Doing", wipLimit: 2 },
    { id: 3, name: "Done" },
  ];
  const counts = new Map([
    [1, 5],
    [2, 2],
    [3, 0],
  ]);
  const countIn = (id: number) => counts.get(id) ?? 0;

  it("lists every column in order and marks the card's own", () => {
    const targets = columnTargets(columns, 1, countIn, false);
    expect(labels(targets)).toEqual(["To do", "Doing", "Done"]);
    expect(current(targets)).toEqual(["To do"]);
  });

  it("closes a full column when WIP limits are hard", () => {
    expect(columnTargets(columns, 1, countIn, true).filter((t) => t.full).map((t) => t.label)).toEqual(["Doing"]);
  });

  it("closes nothing when WIP limits are advisory", () => {
    expect(columnTargets(columns, 1, countIn, false).some((t) => t.full)).toBe(false);
  });

  it("never closes the card's own column, full or not", () => {
    const doing = columnTargets(columns, 2, countIn, true).find((t) => t.label === "Doing");
    expect(doing).toMatchObject({ current: true, full: false });
  });

  it("offers every column to a card off the board", () => {
    const targets = columnTargets(columns, null, countIn, false);
    expect(current(targets)).toEqual([]);
    expect(targets).toHaveLength(3);
  });
});

describe("sprintTargets", () => {
  const sprints = [
    { id: 7, name: "Sprint 7" },
    { id: 8, name: "Sprint 8" },
  ];

  it("puts the backlog first, then the sprints in the order given", () => {
    expect(labels(sprintTargets(card(1, TASK), sprints, "Backlog"))).toEqual(["Backlog", "Sprint 7", "Sprint 8"]);
  });

  it("marks the backlog for work in no sprint", () => {
    expect(current(sprintTargets(card(1, TASK), sprints, "Backlog"))).toEqual(["Backlog"]);
  });

  it("marks the sprint the work is in", () => {
    expect(current(sprintTargets(card(1, TASK, { sprintId: 8 }), sprints, "Backlog"))).toEqual(["Sprint 8"]);
  });

  it("gives a container that cannot be planned nowhere to go", () => {
    expect(sprintTargets(card(1, STORY_SET), sprints, "Backlog")).toEqual([]);
  });

  it("offers everything to a plannable container, as it is never in a sprint itself", () => {
    const targets = sprintTargets(card(1, FEATURE), sprints, "Backlog");
    expect(targets).toHaveLength(3);
    expect(current(targets)).toEqual([]);
  });
});

describe("parentTargets", () => {
  const epic = card(20, EPIC);
  const feature = card(10, FEATURE, { parentId: 20 });
  const otherFeature = card(11, FEATURE);
  const storySet = card(12, STORY_SET);
  const containers = [epic, feature, otherFeature, storySet];
  const levelTitle = (rank: number) => ({ 1: "Features", 2: "Epics" })[rank] ?? String(rank);
  const out = (rank: number) => `No ${({ 1: "Feature", 2: "Epic" })[rank]}`;

  it("groups the containers a card may join by level, highest first", () => {
    const groups = parentTargets(card(1, TASK), containers, typeOf, levelTitle, out);
    expect(groups.map((g) => g.title)).toEqual(["Epics", "Features"]);
    expect(labels(groups[1].targets)).toEqual(["Feature 10", "Feature 11"]);
  });

  it("leaves out a container whose type does not take the card", () => {
    const features = parentTargets(card(1, TASK), containers, typeOf, levelTitle, out)[1];
    expect(labels(features.targets)).not.toContain("Story set 12");
    const forStory = parentTargets(card(2, STORY), containers, typeOf, levelTitle, out)[1];
    expect(labels(forStory.targets)).toContain("Story set 12");
  });

  it("offers a container only containers on a higher level, and never itself", () => {
    const groups = parentTargets(feature, containers, typeOf, levelTitle, out);
    expect(groups.map((g) => g.title)).toEqual(["Epics"]);
    expect(groups[0].targets.map((t) => t.destination)).not.toContainEqual({ kind: "parent", parentId: feature.id });
  });

  it("marks the card's container and leads its level with the way out", () => {
    const groups = parentTargets(card(1, TASK, { parentId: 11 }), containers, typeOf, levelTitle, out);
    const features = groups.find((g) => g.title === "Features")!;
    expect(features.targets[0]).toMatchObject({ label: "No Feature", destination: { kind: "parent", parentId: null } });
    expect(current(features.targets)).toEqual(["Feature 11"]);
  });

  it("offers no way out to a card in no container", () => {
    const groups = parentTargets(card(1, TASK), containers, typeOf, levelTitle, out);
    expect(groups.flatMap((g) => g.targets).some((t) => t.destination.kind === "parent" && t.destination.parentId === null)).toBe(false);
  });

  it("leaves a parent outside the containers given, in a program above, alone", () => {
    const groups = parentTargets(card(1, TASK, { parentId: 999 }), containers, typeOf, levelTitle, out);
    expect(groups.flatMap((g) => g.targets).some((t) => t.destination.kind === "parent" && t.destination.parentId === null)).toBe(false);
  });

  it("names each container by its ref beneath its title", () => {
    const features = parentTargets(card(1, TASK), containers, typeOf, levelTitle, out)[1];
    expect(features.targets[0]).toMatchObject({ label: "Feature 10", detail: "AP-10" });
  });
});
