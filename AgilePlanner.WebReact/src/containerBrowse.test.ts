import { describe, expect, it } from "vitest";
import { ALL_LEVELS, chosenLevel, levelAbove, moveDestinations, unassignedBuckets } from "./containerBrowse";
import type { CardDto, CardTypeDefinitionDto, HierarchyLevelDto, OutsideLevelDto } from "./types";

const level = (id: number, rank: number, name: string): HierarchyLevelDto => ({ id, rank, name, pluralName: `${name}s` });
const WORK = level(1, 0, "Work");
const FEATURE = level(2, 1, "Feature");
const EPIC = level(3, 2, "Epic");
const PROGRAM_EPIC = level(4, 3, "Program Epic");
const HIERARCHY = [WORK, FEATURE, EPIC, PROGRAM_EPIC];

// Type ids: a story is 1, a feature 10, an epic 20, a program epic 30, a theme 21.
const card = (id: number, type: number, levelRank: number, parentId: number | null = null) =>
  ({ id, type, levelRank, parentId }) as unknown as CardDto;
const type = (id: number, level: number, over: Partial<CardTypeDefinitionDto> = {}) =>
  ({ type: id, kind: "Container", scope: "Project", level, allowedChildTypeIds: [], ...over }) as CardTypeDefinitionDto;
const outside = (levelId: number, itemCount: number) => ({ levelId, itemCount }) as OutsideLevelDto;

describe("chosenLevel", () => {
  it("shows every level when the address names none", () => {
    expect(chosenLevel(null, [FEATURE, EPIC], HIERARCHY)).toBe(ALL_LEVELS);
    expect(chosenLevel("", [FEATURE, EPIC], HIERARCHY)).toBe(ALL_LEVELS);
  });

  it("shows a project's only level without being asked", () => {
    expect(chosenLevel(null, [EPIC], HIERARCHY)).toBe(EPIC);
  });

  it("shows the level the address names, even one the project's types no longer use", () => {
    expect(chosenLevel("2", [FEATURE, EPIC], HIERARCHY)).toBe(FEATURE);
    expect(chosenLevel("4", [FEATURE, EPIC], HIERARCHY)).toBe(PROGRAM_EPIC);
  });

  it("knows no level that is gone, or the work level", () => {
    expect(chosenLevel("99", [FEATURE, EPIC], HIERARCHY)).toBe("unknown");
    expect(chosenLevel("1", [FEATURE, EPIC], HIERARCHY)).toBe("unknown");
    expect(chosenLevel("epics", [FEATURE, EPIC], HIERARCHY)).toBe("unknown");
  });
});

describe("unassignedBuckets", () => {
  const epic = card(10, 20, 2);
  const featureInEpic = card(20, 10, 1, 10);
  const featureAlone = card(21, 10, 1);

  it("lists a level with work in no container on it, or containers below it in none", () => {
    const buckets = unassignedBuckets([FEATURE, EPIC], [outside(2, 3)], [epic, featureInEpic, featureAlone]);

    expect(buckets.map((b) => [b.level.id, b.work?.itemCount ?? 0, b.containers])).toEqual([
      [2, 3, 0],
      [3, 0, 1],
    ]);
  });

  it("leaves out a level with nothing in its bucket", () => {
    expect(unassignedBuckets([FEATURE, EPIC], [outside(2, 0)], [epic, featureInEpic])).toEqual([]);
    expect(unassignedBuckets([FEATURE], undefined, [featureAlone])).toEqual([]);
  });
});

describe("moveDestinations", () => {
  const types = [type(10, 1), type(20, 2), type(30, 3), type(21, 2, { allowedChildTypeIds: [1] })];
  const feature = card(1, 10, 1);
  const epic = card(2, 20, 2);
  const otherEpic = card(3, 20, 2);
  const programEpic = card(4, 30, 3);
  const theme = card(5, 21, 2);
  const containers = [feature, epic, otherEpic, programEpic, theme];

  it("offers the containers above a pick that may hold it", () => {
    expect(moveDestinations([feature], containers, types)).toEqual([epic, otherEpic, programEpic]);
  });

  it("offers picks from different levels only what is above them all", () => {
    expect(moveDestinations([feature, epic], containers, types)).toEqual([programEpic]);
  });

  it("offers nothing for no picks, or a type it does not know", () => {
    expect(moveDestinations([], containers, types)).toEqual([]);
    expect(moveDestinations([card(9, 99, 1)], containers, types)).toEqual([]);
  });
});

describe("levelAbove", () => {
  it("is the project's next level above the highest pick", () => {
    expect(levelAbove([card(1, 10, 1)], [FEATURE, EPIC])).toBe(EPIC);
    expect(levelAbove([card(1, 10, 1), card(2, 20, 2)], [FEATURE, EPIC, PROGRAM_EPIC])).toBe(PROGRAM_EPIC);
  });

  it("is none with nothing above, or nothing picked", () => {
    expect(levelAbove([card(2, 20, 2)], [FEATURE, EPIC])).toBeUndefined();
    expect(levelAbove([], [FEATURE, EPIC])).toBeUndefined();
  });
});
