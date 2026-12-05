import { describe, expect, it } from "vitest";
import { containerLevelsOf, inContainerOn, isInside } from "./projectLevels";
import { ProjectType, type CardDto, type CardTypeDefinitionDto, type HierarchyLevelDto } from "./types";

const level = (id: number, rank: number, name: string): HierarchyLevelDto => ({ id, rank, name, pluralName: `${name}s` });
const LEVELS = [level(1, 0, "Work"), level(2, 1, "Feature"), level(3, 2, "Epic"), level(4, 3, "Program Epic")];

const type = (over: Partial<CardTypeDefinitionDto>): CardTypeDefinitionDto =>
  ({ kind: "Container", scope: "Project", isRetired: false, isHidden: false, ...over }) as CardTypeDefinitionDto;

describe("containerLevelsOf", () => {
  it("lists the levels the project's offered containers sit on, lowest first", () => {
    const types = [
      type({ level: 2 }),
      type({ level: 1 }),
      type({ level: 0, kind: "WorkItem" }),
      type({ level: 3, scope: "Program" }), // not offered in a project
      type({ level: 3, isRetired: true }),
    ];

    expect(containerLevelsOf(types, ProjectType.Scrum, LEVELS).map((l) => l.id)).toEqual([2, 3]);
  });
});

describe("inContainerOn", () => {
  const card = (id: number, levelRank: number, parentId: number | null = null) => ({ id, levelRank, parentId }) as CardDto;

  it("finds a container on the level anywhere above, and not one on another level", () => {
    const containers = [card(1, 2), card(2, 1, 1), card(3, 1)];

    expect(inContainerOn(card(9, 0, 2), 2, containers)).toBe(true);
    expect(inContainerOn(card(9, 0, 1), 1, containers)).toBe(false);
    expect(inContainerOn(card(9, 0, 99), 2, containers)).toBe(false);
  });

  it("knows which container holds a card at any depth", () => {
    const containers = [card(1, 2), card(2, 1, 1)];

    expect(isInside(card(9, 0, 2), 1, containers)).toBe(true);
    expect(isInside(card(9, 0, 2), 2, containers)).toBe(true);
    expect(isInside(card(9, 0, 1), 2, containers)).toBe(false);
  });
});
