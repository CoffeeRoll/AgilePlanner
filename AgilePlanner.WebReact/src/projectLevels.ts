import { useGetCardLevelsQuery, useGetCardTypesQuery, useGetProjectQuery } from "./store/api";
import { offeredTypes } from "./quickAdd";
import { ProjectType, type CardDto, type CardTypeDefinitionDto, type HierarchyLevelDto } from "./types";

/**
 * The container levels a project's types use, lowest first: the levels its Containers page lists
 * and offers in its type filter (Specs/PlanningLayouts.md, "One page for every level"). A level no
 * type the project offers sits on is left out, so a project that only uses epics sees Epics alone.
 */
export function containerLevelsOf(
  types: readonly CardTypeDefinitionDto[],
  projectType: ProjectType,
  levels: readonly HierarchyLevelDto[],
): HierarchyLevelDto[] {
  const ranks = new Set(
    offeredTypes([...types], projectType)
      .filter((t) => t.kind === "Container" && t.level != null)
      .map((t) => t.level as number),
  );
  return levels.filter((l) => ranks.has(l.rank)).sort((a, b) => a.rank - b.rank);
}

/** The container levels a project uses, lowest first, and whether they are still loading. */
export function useProjectLevels(projectId: number): { levels: HierarchyLevelDto[]; isLoading: boolean } {
  const { data: project, isLoading: projectLoading } = useGetProjectQuery(projectId);
  const { data: types = [], isLoading: typesLoading } = useGetCardTypesQuery(projectId);
  const { data: levels = [], isLoading: levelsLoading } = useGetCardLevelsQuery();
  return {
    levels: project ? containerLevelsOf(types, project.type, levels) : [],
    isLoading: projectLoading || typesLoading || levelsLoading,
  };
}

/** Whether `containerId` holds `card` at any depth, among the containers given. */
export function isInside(card: CardDto, containerId: number, containers: readonly CardDto[]): boolean {
  const byId = new Map(containers.map((c) => [c.id, c]));
  const seen = new Set<number>();
  for (let id = card.parentId; id != null && !seen.has(id); id = byId.get(id)?.parentId) {
    if (id === containerId) return true;
    seen.add(id);
  }
  return false;
}

/**
 * Whether a container on level `rank` holds `card`, among the containers given. A parent outside
 * them (in a program above) ends the walk.
 */
export function inContainerOn(card: CardDto, rank: number, containers: readonly CardDto[]): boolean {
  const byId = new Map(containers.map((c) => [c.id, c]));
  const seen = new Set<number>();
  for (let id = card.parentId; id != null && !seen.has(id); id = byId.get(id)?.parentId) {
    seen.add(id);
    const parent = byId.get(id);
    if (!parent) return false;
    if (parent.levelRank === rank) return true;
  }
  return false;
}
