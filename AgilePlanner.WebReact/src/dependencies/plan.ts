/**
 * How each link and card on the dependency graph is drawn, from the problems the server found
 * (Specs/DependencyGraph.md, "Arrows" and "Problems"). The server decides what is wrong; this only
 * decides how it looks and reads.
 */
import type { CardLinkDto, DependencyCardDto, DependencyGraphDto, DependencyProblemDto, DependencySprintDto, LinkTypeDto } from "../types";

/**
 * - `fine`: sets an order, nothing wrong;
 * - `done`: sets an order, and one end is done, so nothing waits;
 * - `warning`: the same sprint, or overlapping;
 * - `error`: out of order, or the prerequisite is not planned;
 * - `loop`: part of a loop;
 * - `noOrder`: a link whose type sets no order, drawn and never checked.
 */
export type LinkStatus = "fine" | "done" | "warning" | "error" | "loop" | "noOrder";

export interface LinkLook {
  status: LinkStatus;
  /** The problem the link is part of, if any. */
  problem?: DependencyProblemDto;
  /** True when the type reads the same both ways: no arrowhead. */
  symmetric: boolean;
}

export function isSymmetric(type: Pick<LinkTypeDto, "forwardLabel" | "reverseLabel"> | undefined): boolean {
  return !!type && (!type.reverseLabel.trim() || type.forwardLabel.trim() === type.reverseLabel.trim());
}

const RANK: Record<LinkStatus, number> = { loop: 5, error: 4, warning: 3, fine: 2, done: 1, noOrder: 0 };

/** The look of every link, by id. */
export function linkLooks(graph: DependencyGraphDto, types: readonly LinkTypeDto[]): Map<number, LinkLook> {
  const typeById = new Map(types.map((t) => [t.id, t]));
  const cardById = new Map(graph.cards.map((c) => [c.id, c]));
  const problemOf = new Map<number, DependencyProblemDto>();
  for (const problem of graph.problems) {
    for (const linkId of problem.linkIds) {
      const before = problemOf.get(linkId);
      if (!before || RANK[statusOf(problem)] > RANK[statusOf(before)]) problemOf.set(linkId, problem);
    }
  }
  const looks = new Map<number, LinkLook>();
  for (const link of graph.links) {
    const type = typeById.get(link.linkTypeId);
    const symmetric = isSymmetric(type);
    const problem = problemOf.get(link.id);
    let status: LinkStatus;
    if (!type?.setsOrder) status = "noOrder";
    else if (problem) status = statusOf(problem);
    else if (cardById.get(link.sourceCardId)?.isDone || cardById.get(link.targetCardId)?.isDone) status = "done";
    else status = "fine";
    looks.set(link.id, { status, problem, symmetric });
  }
  return looks;
}

function statusOf(problem: DependencyProblemDto): LinkStatus {
  if (problem.kind === "loop") return "loop";
  return problem.severity === "error" ? "error" : "warning";
}

/** How many problems each card is part of. */
export function problemCounts(problems: readonly DependencyProblemDto[]): Map<number, number> {
  const counts = new Map<number, number>();
  for (const problem of problems) {
    for (const id of new Set(problem.cardIds)) counts.set(id, (counts.get(id) ?? 0) + 1);
  }
  return counts;
}

/** Problems with errors first, then by kind, so the panel reads worst first. */
export function sortedProblems(problems: readonly DependencyProblemDto[]): DependencyProblemDto[] {
  const order = ["loop", "outOfOrder", "notPlanned", "sameSprint", "overlaps"];
  return [...problems].sort(
    (a, b) =>
      (a.severity === b.severity ? 0 : a.severity === "error" ? -1 : 1) || order.indexOf(a.kind) - order.indexOf(b.kind),
  );
}

/** The cards everything in `cardId`'s chain: everything it waits on and everything waiting on it. */
export function chainOf(cardId: number, links: readonly CardLinkDto[], orderTypeIds: ReadonlySet<number>): Set<number> {
  const forward = new Map<number, number[]>();
  const backward = new Map<number, number[]>();
  for (const link of links) {
    if (!orderTypeIds.has(link.linkTypeId)) continue;
    forward.set(link.sourceCardId, [...(forward.get(link.sourceCardId) ?? []), link.targetCardId]);
    backward.set(link.targetCardId, [...(backward.get(link.targetCardId) ?? []), link.sourceCardId]);
  }
  const chain = new Set<number>([cardId]);
  for (const next of [forward, backward]) {
    const queue = [cardId];
    while (queue.length) {
      const id = queue.shift()!;
      for (const other of next.get(id) ?? []) {
        if (!chain.has(other)) {
          chain.add(other);
          queue.push(other);
        }
      }
    }
  }
  // A focused card's "relates to" neighbours stay in view: they are part of its story.
  for (const link of links) {
    if (orderTypeIds.has(link.linkTypeId)) continue;
    if (link.sourceCardId === cardId) chain.add(link.targetCardId);
    if (link.targetCardId === cardId) chain.add(link.sourceCardId);
  }
  return chain;
}

/** True when linking `source` to `target` with an order type would close a loop of open cards. */
export function wouldLoop(
  source: number,
  target: number,
  links: readonly CardLinkDto[],
  orderTypeIds: ReadonlySet<number>,
  cards: ReadonlyMap<number, DependencyCardDto>,
): number[] | null {
  // A path from target back to source through order links among open cards closes the loop.
  const next = new Map<number, number[]>();
  for (const link of links) {
    if (!orderTypeIds.has(link.linkTypeId)) continue;
    if (cards.get(link.sourceCardId)?.isDone || cards.get(link.targetCardId)?.isDone) continue;
    next.set(link.sourceCardId, [...(next.get(link.sourceCardId) ?? []), link.targetCardId]);
  }
  const cameFrom = new Map<number, number>();
  const queue = [target];
  const seen = new Set([target]);
  while (queue.length) {
    const id = queue.shift()!;
    if (id === source) {
      const path = [source];
      while (path[path.length - 1] !== target) path.push(cameFrom.get(path[path.length - 1])!);
      path.reverse();
      return [source, ...path];
    }
    for (const other of next.get(id) ?? []) {
      if (!seen.has(other)) {
        seen.add(other);
        cameFrom.set(other, id);
        queue.push(other);
      }
    }
  }
  return null;
}

/** The ids of the link types that set an order. */
export function orderTypeIds(types: readonly LinkTypeDto[]): Set<number> {
  return new Set(types.filter((t) => t.setsOrder).map((t) => t.id));
}

export type SprintsById = ReadonlyMap<number, DependencySprintDto>;
