import { describe, expect, it } from "vitest";
import { canParent } from "./hierarchy";
import { CardType, type CardTypeDefinitionDto } from "./types";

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
