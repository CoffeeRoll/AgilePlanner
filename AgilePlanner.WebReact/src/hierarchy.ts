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
