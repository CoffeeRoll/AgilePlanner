import type { CardTypeDefinitionDto } from "./types";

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
