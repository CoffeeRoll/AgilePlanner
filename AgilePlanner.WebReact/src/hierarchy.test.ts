import { describe, expect, it } from "vitest";
import { canParent, leavesByLevel, outsideLevel, workUnder } from "./hierarchy";
import { CardType, type CardDto, type CardTypeDefinitionDto } from "./types";

/**
 * The client's copy of the server's parenting rule. The two must agree: a parent offered here and
 * refused there is a dead choice, and one refused here and allowed there is a missing one.
 */

const type = (over: Partial<CardTypeDefinitionDto> & { type: CardType; name: string }): CardTypeDefinitionDto => ({
  color: "#000000",
  kind: "WorkItem",
  isBuiltIn: true,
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

const container = (t: number, name: string, level: number, over: Partial<CardTypeDefinitionDto> = {}) =>
  type({ type: t as CardType, name, kind: "Container", schedulable: false, canContainChildren: true, level, ...over });

const STORY = type({ type: CardType.Story, name: "Story" });
const MILESTONE = type({ type: CardType.Milestone, name: "Milestone", kind: "Marker", level: null, scope: "Both" });
const FEATURE = container(8, "Feature", 1);
const EPIC = container(CardType.Epic, "Epic", 2);
const PROGRAM_EPIC = container(CardType.ProgramEpic, "Program Epic", 3, {
  scope: "Program",
  allowedChildTypeIds: [CardType.Epic, CardType.ProgramEpic],
});

describe("canParent", () => {
  it("puts work in a feature, a feature in an epic, and work straight in an epic", () => {
    expect(canParent(STORY, FEATURE, "SameProject")).toBe(true);
    expect(canParent(FEATURE, EPIC, "SameProject")).toBe(true);
    expect(canParent(STORY, EPIC, "SameProject")).toBe(true);
  });

  it("puts nothing under work or a marker, and nothing on its own level in a project", () => {
    expect(canParent(STORY, STORY, "SameProject")).toBe(false);
    expect(canParent(STORY, MILESTONE, "SameProject")).toBe(false);
    expect(canParent(EPIC, EPIC, "SameProject")).toBe(false);
  });

  it("lets an allowed-children list narrow what a container holds", () => {
    expect(canParent(EPIC, PROGRAM_EPIC, "ParentProgram")).toBe(true);
    expect(canParent(FEATURE, PROGRAM_EPIC, "ParentProgram")).toBe(false);
  });

  it("allows the same level across a program boundary, for a program-scoped parent only", () => {
    expect(canParent(PROGRAM_EPIC, PROGRAM_EPIC, "ParentProgram")).toBe(true);
    expect(canParent(FEATURE, EPIC, "ParentProgram")).toBe(false);
  });

  it("lets a marker mark a container of its own project only", () => {
    expect(canParent(MILESTONE, EPIC, "SameProject")).toBe(true);
    expect(canParent(MILESTONE, PROGRAM_EPIC, "ParentProgram")).toBe(false);
  });

  it("refuses a parent anywhere else", () => {
    expect(canParent(STORY, EPIC, "Elsewhere")).toBe(false);
  });
});

describe("workUnder", () => {
  const card = (id: number, parentId: number | null, schedulable: boolean) =>
    ({ id, parentId, schedulable }) as CardDto;

  it("counts work at any depth and walks through the containers on the way", () => {
    const cards = [
      card(1, null, false), // epic
      card(2, 1, false), // feature in it
      card(3, 2, true), // story in the feature
      card(4, 1, true), // story straight in the epic
      card(5, null, true), // elsewhere
    ];

    expect(workUnder(cards, 1).map((c) => c.id).sort()).toEqual([3, 4]);
    expect(workUnder(cards, 2).map((c) => c.id)).toEqual([3]);
  });
});

describe("outsideLevel", () => {
  const types = new Map<number, CardTypeDefinitionDto>([[STORY.type, STORY], [8, FEATURE], [EPIC.type, EPIC]]);
  const card = (id: number, t: CardTypeDefinitionDto, parentId: number | null = null) =>
    ({ id, type: t.type, parentId, levelRank: t.level }) as CardDto;
  const epic = card(1, EPIC);
  const inEpic = card(2, FEATURE, 1);
  const loose = card(3, FEATURE);
  const inLooseFeature = card(4, STORY, 3);
  const looseStory = card(5, STORY);
  const programParent = card(6, FEATURE, 99);
  const cards = [epic, inEpic, loose, inLooseFeature, looseStory, programParent];
  const outside = outsideLevel(cards, (c) => types.get(c.type), [EPIC], 2).map((c) => c.id);

  it("lists the containers below a level that sit in none of its containers", () => {
    expect(outside).toEqual([3, 6]);
  });

  /** The backlog column lists work in no container already; a second list would only repeat it. */
  it("leaves work out, even work in no container at all", () => {
    expect(outside).not.toContain(4);
    expect(outside).not.toContain(5);
  });
});

describe("leavesByLevel", () => {
  const card = (id: number, levelRank: number, parentId: number | null = null) => ({ id, levelRank, parentId }) as CardDto;
  const epic = card(1, 2);
  const feature = card(2, 1, 1);
  const storyInFeature = card(3, 0, 2);
  const storyInEpic = card(4, 0, 1);
  const looseFeature = card(5, 1);
  const inProgramEpic = card(6, 1, 99);
  const cards = [epic, feature, storyInFeature, storyInEpic, looseFeature, inProgramEpic];

  it("takes a card out of a container on the level", () => {
    expect(leavesByLevel(feature, cards, 2)).toBe(true);
    expect(leavesByLevel(storyInEpic, cards, 2)).toBe(true);
    expect(leavesByLevel(storyInFeature, cards, 1)).toBe(true);
  });

  /** Clearing the story's parent there would take it out of its feature, not out of the epic. */
  it("refuses a card whose container is on another level", () => {
    expect(leavesByLevel(storyInFeature, cards, 2)).toBe(false);
    expect(leavesByLevel(storyInEpic, cards, 1)).toBe(false);
  });

  it("refuses a card in no container, or in one outside the cards given", () => {
    expect(leavesByLevel(looseFeature, cards, 2)).toBe(false);
    expect(leavesByLevel(inProgramEpic, cards, 2)).toBe(false);
  });
});
