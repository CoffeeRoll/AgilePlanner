/**
 * Where the dependency graph puts its cards (Specs/DependencyGraph.md, "Layouts").
 *
 * - **Flow** lays cards out left to right in layers: a card is to the right of everything it waits
 *   on. A link that sets no order moves nothing, except a card with no order links at all, which
 *   goes beside the card it relates to instead of wherever there is room.
 * - **Sprint lanes** fixes each card's column by when it is planned: completed sprints in one
 *   "Earlier" lane, the active sprint, each planned sprint in order, the backlog, and a last lane
 *   for cards that cannot be placed. Inside a lane, cards run left to right by their chains, so an
 *   arrow that runs right to left across lanes is out of order, and so is one from the backlog to
 *   a sprint: unplanned work comes after everything planned. The backlog can instead be the first
 *   column, or a row under the sprints, where each card sits below the cards it links to, so its
 *   arrows stay short instead of crossing every sprint.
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

/** Where Sprint lanes puts the backlog: a column after the sprints, one before them, or a row under them. */
export type BacklogPlace = "right" | "left" | "below";

/** A stored backlog place, or the default (after the sprints) for anything else. */
export function backlogPlace(value: unknown): BacklogPlace {
  return value === "left" || value === "below" ? value : "right";
}

/** The row under the sprints is never narrower than this many cards. */
const MIN_BACKLOG_ROW_CARDS = 4;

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

/**
 * The sprints Sprint lanes gives a column. With `every`, each of this project's active and planned
 * sprints, empty or not, so any card can be dragged into any of them. Without it, only the ones a
 * card lands in, and those in `keep` (the scope's own sprint, and sprints made on the page).
 * Completed sprints and other projects' sprints always stay: they place cards rather than make
 * columns.
 */
export function laneSprints(
  sprints: readonly DependencySprintDto[],
  cards: readonly DependencyCardDto[],
  projectId: number,
  every: boolean,
  keep: ReadonlySet<number> = new Set(),
): readonly DependencySprintDto[] {
  if (every) return sprints;
  const byId = new Map(sprints.map((s) => [s.id, s]));
  const open = sprints.filter((s) => s.projectId === projectId && s.status !== 2).sort((a, b) => a.ordinal - b.ordinal);
  const used = new Set(cards.map((card) => laneOf(card, projectId, byId, open)));
  return sprints.filter(
    (s) => s.projectId !== projectId || s.status === 2 || used.has(`sprint:${s.id}`) || keep.has(s.id),
  );
}

/** Columns per sprint, in sprint order, with the backlog as the last or first column, or a row below. */
export function laneLayout(
  cards: readonly DependencyCardDto[],
  sprints: readonly DependencySprintDto[],
  projectId: number,
  edges: readonly LayoutEdge[],
  backlogAt: BacklogPlace = "right",
): LaneLayout {
  const sprintById = new Map(sprints.map((s) => [s.id, s]));
  const open = sprints
    .filter((s) => s.projectId === projectId && s.status !== 2)
    .sort((a, b) => a.ordinal - b.ordinal);
  // The columns, left to right. The backlog is always a member; it is a column unless it is below.
  const order: string[] = [
    ...(backlogAt === "left" ? ["backlog"] : []),
    "earlier",
    ...open.map((s) => `sprint:${s.id}`),
    ...(backlogAt === "right" ? ["backlog"] : []),
    "elsewhere",
  ];
  const members = new Map<string, string[]>([...order, "backlog"].map((key) => [key, []]));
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
  if (backlogAt === "below") {
    lanes.push(backlogRow(members.get("backlog")!, positions, edges, rankInLane, x - LANE_GAP, height + LANE_GAP));
  }
  return { positions, lanes };
}

/**
 * The backlog as a row under the sprint columns, as wide as they are. A card sits under the middle
 * of the cards it links to; cards that would overlap move right, and a full row wraps to another.
 * Cards with no link out of the backlog follow, in their own chain order.
 */
function backlogRow(
  ids: readonly string[],
  positions: Map<string, Point>,
  edges: readonly LayoutEdge[],
  rankInLane: ReadonlyMap<string, number>,
  columnsWidth: number,
  top: number,
): Lane {
  const step = NODE_WIDTH + NODE_GAP;
  const width = Math.max(columnsWidth, MIN_BACKLOG_ROW_CARDS * step - NODE_GAP + 2 * LANE_PADDING);
  const left = LANE_PADDING;
  const right = width - LANE_PADDING - NODE_WIDTH;
  const inRow = new Set(ids);
  const wanted = new Map<string, number>();
  for (const id of ids) {
    const others = edges
      .flatMap((e) => (e.source === id ? [e.target] : e.target === id ? [e.source] : []))
      .filter((other) => !inRow.has(other) && positions.has(other))
      .map((other) => positions.get(other)!.x);
    if (others.length > 0) {
      const middle = others.reduce((sum, value) => sum + value, 0) / others.length;
      wanted.set(id, Math.min(Math.max(middle, left), right));
    }
  }
  const ordered = ids
    .map((id, index) => ({ id, index }))
    .sort((a, b) => {
      const wa = wanted.get(a.id);
      const wb = wanted.get(b.id);
      if (wa != null && wb != null) return wa - wb || a.index - b.index;
      if (wa != null || wb != null) return wa != null ? -1 : 1;
      return (rankInLane.get(a.id) ?? 0) - (rankInLane.get(b.id) ?? 0) || a.index - b.index;
    });

  let row = 0;
  let next = left;
  for (const { id } of ordered) {
    let at = Math.max(wanted.get(id) ?? next, next);
    if (at > right) {
      row += 1;
      next = left;
      at = Math.max(wanted.get(id) ?? next, next);
    }
    positions.set(id, { x: at, y: top + LANE_HEADER + row * (NODE_HEIGHT + NODE_GAP) });
    next = at + step;
  }
  const height = LANE_HEADER + (row + 1) * (NODE_HEIGHT + NODE_GAP) + LANE_PADDING;
  return { key: "backlog", kind: "backlog", x: 0, y: top, width, height };
}
