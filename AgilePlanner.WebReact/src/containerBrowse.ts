import { canParent } from "./hierarchy";
import { inContainerOn } from "./projectLevels";
import type { CardDto, CardTypeDefinitionDto, HierarchyLevelDto, OutsideLevelDto } from "./types";

/**
 * The rules of the Containers page (Specs/PlanningLayouts.md, "One page for every level"): which
 * level it shows, the "No {level}" buckets it lists, and where picked containers may move. Pure,
 * so they can be tested without a component.
 */

/** No level in the address: every level the project uses, or its only one. */
export const ALL_LEVELS = null;

/**
 * The level the page shows, from the `?level=` in its address. With none given it is every level
 * ({@link ALL_LEVELS}), unless the project uses only one, which is then the page's. `"unknown"`
 * when the address names no container level: one since removed, or the work level.
 */
export function chosenLevel(
  param: string | null,
  projectLevels: readonly HierarchyLevelDto[],
  hierarchyLevels: readonly HierarchyLevelDto[],
): HierarchyLevelDto | typeof ALL_LEVELS | "unknown" {
  if (param == null || param === "") return projectLevels.length === 1 ? projectLevels[0] : ALL_LEVELS;
  const level = hierarchyLevels.find((l) => String(l.id) === param);
  return level && level.rank > 0 ? level : "unknown";
}

/** One level's "No {level}" bucket: the work in no container on it, and the containers below it in none. */
export interface Unassigned {
  level: HierarchyLevelDto;
  /** The work, as the server counts it; missing when it counts none. */
  work?: OutsideLevelDto;
  /** How many containers below the level sit in no container on it. */
  containers: number;
}

/** The buckets of the levels given, in their order, leaving out each one with nothing in it. */
export function unassignedBuckets(
  levels: readonly HierarchyLevelDto[],
  outside: readonly OutsideLevelDto[] | undefined,
  containers: readonly CardDto[],
): Unassigned[] {
  return levels
    .map((level) => ({
      level,
      work: outside?.find((o) => o.levelId === level.id),
      containers: containers.filter((c) => (c.levelRank ?? 0) < level.rank && !inContainerOn(c, level.rank, containers)).length,
    }))
    .filter((b) => (b.work?.itemCount ?? 0) > 0 || b.containers > 0);
}

/**
 * Where every picked container may move together: a container above each of them that the
 * server's rule lets each one go in. Picks from different levels are offered only the containers
 * above the highest of them.
 */
export function moveDestinations(
  picked: readonly CardDto[],
  containers: readonly CardDto[],
  types: readonly CardTypeDefinitionDto[],
): CardDto[] {
  if (picked.length === 0) return [];
  const typeOf = (c: CardDto) => types.find((t) => t.type === c.type);
  return containers.filter((c) => {
    const parent = typeOf(c);
    return picked.every((p) => {
      const child = typeOf(p);
      return (c.levelRank ?? 0) > (p.levelRank ?? 0) && !!child && !!parent && canParent(child, parent, "SameProject");
    });
  });
}

/**
 * The level picked containers leave when moved out of theirs: the project's next level above all
 * of them. None when the project has nothing above the highest, so there is nothing to leave.
 */
export function levelAbove(
  picked: readonly CardDto[],
  projectLevels: readonly HierarchyLevelDto[],
): HierarchyLevelDto | undefined {
  if (picked.length === 0) return undefined;
  const top = Math.max(...picked.map((p) => p.levelRank ?? 0));
  return projectLevels.find((l) => l.rank > top);
}
