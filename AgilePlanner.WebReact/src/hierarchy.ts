import type { CardDto, CardTypeDefinitionDto } from "./types";

/** Where a proposed parent is, seen from the card that would go under it. */
export type ParentPlace = "SameProject" | "ParentProgram" | "Elsewhere";

/**
 * Whether a card of type `child` may sit under a card of type `parent` at `place`: the server's
 * rule (`CardHierarchy.CanParent`, Specs/CardHierarchy.md), mirrored so a picker or a drop target
 * offers only what the server will accept.
 *
 * A container holds lower levels in its own project, and the same level or lower across a program
 * boundary when its scope reaches programs. An allowed-children list narrows that. Work and
 * markers hold nothing, and a marker may only mark a container of its own project.
 */
export function canParent(child: CardTypeDefinitionDto, parent: CardTypeDefinitionDto, place: ParentPlace): boolean {
  if (parent.kind !== "Container" || parent.level == null) return false;
  if (parent.allowedChildTypeIds.length > 0 && !parent.allowedChildTypeIds.includes(child.type)) return false;
  if (child.kind === "Marker") return place === "SameProject";
  const childRank = child.level ?? 0;
  if (place === "SameProject") return parent.level > childRank;
  if (place === "ParentProgram") return (parent.scope === "Program" || parent.scope === "Both") && parent.level >= childRank;
  return false;
}

/**
 * The containers that could go in a container on level `rank` but sit in none on that level: what
 * the level's "No {level}" bucket lists, so they can be dragged into one. A feature in no epic is
 * listed; work is not, since work in no container is already the backlog column's. A parent outside
 * the cards given (in a program above) ends the walk.
 */
export function outsideLevel(
  cards: readonly CardDto[],
  typeOf: (c: CardDto) => CardTypeDefinitionDto | undefined,
  levelTypes: readonly CardTypeDefinitionDto[],
  rank: number,
): CardDto[] {
  const byId = new Map(cards.map((c) => [c.id, c]));
  const inOne = (card: CardDto) => {
    const seen = new Set<number>();
    for (let id = card.parentId; id != null && !seen.has(id); id = byId.get(id)?.parentId) {
      seen.add(id);
      const parent = byId.get(id);
      if (!parent) return false;
      if (parent.levelRank === rank) return true;
    }
    return false;
  };
  return cards.filter((c) => {
    const type = typeOf(c);
    if (!type || type.kind !== "Container") return false;
    if ((type.level ?? 0) >= rank) return false;
    return !inOne(c) && levelTypes.some((t) => canParent(type, t, "SameProject"));
  });
}

/**
 * Whether a card dropped on level `rank`'s "No {level}" bucket leaves its container by it: only when
 * that container is on the level. A story in a feature leaves the feature by the Features column's
 * bucket. The Epics column's refuses it: clearing its parent there would take it out of its
 * feature, not out of the epic.
 */
export function leavesByLevel(card: CardDto, cards: readonly CardDto[], rank: number): boolean {
  if (card.parentId == null) return false;
  return cards.find((c) => c.id === card.parentId)?.levelRank === rank;
}

/**
 * The work under a container at any depth, among the cards given: what its progress counts, as the
 * server's does. Containers and markers inside it are walked through, not counted.
 */
export function workUnder(cards: readonly CardDto[], containerId: number): CardDto[] {
  const byParent = new Map<number, CardDto[]>();
  for (const c of cards) {
    if (c.parentId == null) continue;
    const list = byParent.get(c.parentId) ?? [];
    list.push(c);
    byParent.set(c.parentId, list);
  }
  const work: CardDto[] = [];
  const seen = new Set<number>([containerId]);
  const queue = [containerId];
  while (queue.length > 0) {
    for (const child of byParent.get(queue.shift()!) ?? []) {
      if (seen.has(child.id)) continue;
      seen.add(child.id);
      if (child.schedulable) work.push(child);
      else queue.push(child.id);
    }
  }
  return work;
}
