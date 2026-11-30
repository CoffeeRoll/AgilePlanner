/**
 * Where the dependency graph puts its cards (Specs/DependencyGraph.md, "Layouts").
 *
 * - **Flow** lays cards out left to right in layers: a card is to the right of everything it waits
 *   on. A link that sets no order moves nothing, except a card with no order links at all, which
 *   goes beside the card it relates to instead of wherever there is room.
 * - **Sprint lanes** fixes each card's column by when it is planned: completed sprints in one
 *   "Earlier" lane, the active sprint, each planned sprint in order, the backlog, and a last lane
 *   for cards that cannot be placed. Inside a lane, cards run left to right by their chains, so an
 *   arrow that runs right to left across lanes is out of order.
 *
 * Positions are a card's top-left corner, as React Flow wants them.
 */
import { Graph, layout } from "@dagrejs/dagre";
import { parseDay } from "../components/timeline/dates";
import type { DependencyCardDto, DependencySprintDto } from "../types";

export const NODE_WIDTH = 240;
export const NODE_HEIGHT = 96;
const NODE_GAP = 28;
const RANK_GAP = 90;
const LANE_PADDING = 16;
const LANE_GAP = 28;
const LANE_HEADER = 48;

export interface Point {
  x: number;
  y: number;
}

export interface LayoutEdge {
  source: string;
  target: string;
  /** True for a link whose type sets an order: it decides which card goes first. */
  order: boolean;
}

/** Layers left to right by order links, with dagre. */
export function flowLayout(ids: readonly string[], edges: readonly LayoutEdge[]): Map<string, Point> {
  const graph = new Graph();
  graph.setGraph({ rankdir: "LR", nodesep: NODE_GAP, ranksep: RANK_GAP, marginx: 0, marginy: 0 });
  graph.setDefaultEdgeLabel(() => ({}));
  const known = new Set(ids);
  for (const id of ids) graph.setNode(id, { width: NODE_WIDTH, height: NODE_HEIGHT });
  const usable = edges.filter((e) => known.has(e.source) && known.has(e.target) && e.source !== e.target);
  const ordered = new Set(usable.filter((e) => e.order).flatMap((e) => [e.source, e.target]));
  for (const edge of usable) {
    if (edge.order || !ordered.has(edge.source) || !ordered.has(edge.target)) graph.setEdge(edge.source, edge.target);
  }
  layout(graph);
  const positions = new Map<string, Point>();
  for (const id of ids) {
    const node = graph.node(id) as { x: number; y: number };
    positions.set(id, { x: node.x - NODE_WIDTH / 2, y: node.y - NODE_HEIGHT / 2 });
  }
  return positions;
}

export type LaneKind = "earlier" | "sprint" | "backlog" | "elsewhere";

export interface Lane {
  key: string;
  kind: LaneKind;
  /** The sprint, for a sprint lane. */
  sprint?: DependencySprintDto;
  x: number;
  y: number;
  width: number;
  height: number;
}

export interface LaneLayout {
  positions: Map<string, Point>;
  lanes: Lane[];
}

/**
 * The lane a card belongs in: by its sprint when that is one of this project's, otherwise by the
 * dates of its slot against this project's sprints.
 */
export function laneOf(
  card: DependencyCardDto,
  projectId: number,
  sprints: ReadonlyMap<number, DependencySprintDto>,
  openLanes: readonly DependencySprintDto[],
): string {
  const sprint = card.sprintId != null ? sprints.get(card.sprintId) : undefined;
  if (sprint && sprint.projectId === projectId) return sprint.status === 2 ? "earlier" : `sprint:${sprint.id}`;
  const start = sprint ? sprint.startDate : card.startDate ?? card.dueDate;
  if (!start) return card.projectId === projectId && card.sprintId == null ? "backlog" : "elsewhere";
  const day = parseDay(start).getTime();
  for (const lane of openLanes) {
    if (!lane.startDate || !lane.endDate) continue;
    if (day >= parseDay(lane.startDate).getTime() && day <= parseDay(lane.endDate).getTime()) return `sprint:${lane.id}`;
  }
  const first = openLanes.find((s) => s.startDate);
  if (first?.startDate && day < parseDay(first.startDate).getTime()) return "earlier";
  return "elsewhere";
}

/** Columns per sprint, in sprint order. */
export function laneLayout(
  cards: readonly DependencyCardDto[],
  sprints: readonly DependencySprintDto[],
  projectId: number,
  edges: readonly LayoutEdge[],
): LaneLayout {
  const sprintById = new Map(sprints.map((s) => [s.id, s]));
  const open = sprints
    .filter((s) => s.projectId === projectId && s.status !== 2)
    .sort((a, b) => a.ordinal - b.ordinal);
  const order: string[] = ["earlier", ...open.map((s) => `sprint:${s.id}`), "backlog", "elsewhere"];
  const members = new Map<string, string[]>(order.map((key) => [key, []]));
  const laneByCard = new Map<string, string>();
  for (const card of cards) {
    const key = laneOf(card, projectId, sprintById, open);
    members.get(key)!.push(String(card.id));
    laneByCard.set(String(card.id), key);
  }

  // Inside a lane, a card's column is its place in the lane's own chains.
  const rankInLane = new Map<string, number>();
  const within = edges.filter((e) => e.order && laneByCard.get(e.source) && laneByCard.get(e.source) === laneByCard.get(e.target));
  for (const ids of members.values()) for (const id of ids) rankInLane.set(id, 0);
  for (let pass = 0; pass < cards.length; pass++) {
    let moved = false;
    for (const edge of within) {
      const next = (rankInLane.get(edge.source) ?? 0) + 1;
      if (next > (rankInLane.get(edge.target) ?? 0) && next < cards.length) {
        rankInLane.set(edge.target, next);
        moved = true;
      }
    }
    if (!moved) break;
  }

  const positions = new Map<string, Point>();
  const lanes: Lane[] = [];
  let x = 0;
  let tallest = 0;
  for (const key of order) {
    const ids = members.get(key)!;
    if (ids.length === 0 && key !== "backlog" && !key.startsWith("sprint:")) continue;
    const columns = new Map<number, string[]>();
    for (const id of ids) {
      const rank = rankInLane.get(id) ?? 0;
      columns.set(rank, [...(columns.get(rank) ?? []), id]);
    }
    const ranks = [...columns.keys()].sort((a, b) => a - b);
    ranks.forEach((rank, column) => {
      columns.get(rank)!.forEach((id, row) => {
        positions.set(id, {
          x: x + LANE_PADDING + column * (NODE_WIDTH + NODE_GAP),
          y: LANE_HEADER + row * (NODE_HEIGHT + NODE_GAP),
        });
      });
      tallest = Math.max(tallest, columns.get(rank)!.length);
    });
    const width = Math.max(1, ranks.length) * (NODE_WIDTH + NODE_GAP) - NODE_GAP + 2 * LANE_PADDING;
    const sprint = key.startsWith("sprint:") ? sprintById.get(Number(key.slice(7))) : undefined;
    const kind: LaneKind = sprint ? "sprint" : (key as LaneKind);
    lanes.push({ key, kind, sprint, x, y: 0, width, height: 0 });
    x += width + LANE_GAP;
  }
  const height = LANE_HEADER + Math.max(1, tallest) * (NODE_HEIGHT + NODE_GAP) + LANE_PADDING;
  for (const lane of lanes) lane.height = height;
  return { positions, lanes };
}
