import type { CardDto } from "./types";

/**
 * The Containers page's outline (Specs/SprintAndContainerPages.md section 3): containers nested
 * in the containers that hold them, with their work under them. Pure, so the rules of what shows
 * and in what order are tested without a component.
 */

/** One line of the outline. */
export type OutlineRow =
  | {
      kind: "container";
      card: CardDto;
      depth: number;
      /** The container this one is shown inside; null for a top row. */
      parentId: number | null;
      /** Whether anything is inside it to open: containers, or work at any depth. */
      hasChildren: boolean;
      /** Whether it opens: something is inside, or something can be added to it. */
      openable: boolean;
      open: boolean;
      /** Shown only because something inside it matches the filters. */
      muted: boolean;
    }
  | { kind: "work"; card: CardDto; depth: number; parentId: number }
  /** An open container whose work has not arrived yet. */
  | { kind: "loading"; depth: number; parentId: number }
  /** The last row of an open container, for adding to it: `card` is the container. */
  | { kind: "add"; card: CardDto; depth: number; parentId: number };

export interface OutlineInput {
  /** Every container in the project, with its roll-ups. */
  containers: readonly CardDto[];
  /** The containers in the page's sort, every one of them: siblings keep this order. */
  sorted: readonly CardDto[];
  /** The ids that pass the page's filters. The rest show only to hold one that does. */
  matched: ReadonlySet<number>;
  /** The containers open as this reader left them. */
  open: ReadonlySet<number>;
  /** Opened as well, without changing what is remembered: the path to every match. */
  reveal?: ReadonlySet<number>;
  /** A container's own work, in order; undefined while it loads. */
  workOf: (containerId: number) => readonly CardDto[] | undefined;
  /**
   * Someone who can edit is looking: every container opens, empty ones too, and ends with a row
   * for adding to it.
   */
  adding?: boolean;
}

/**
 * The containers with no parent container in the project: a feature in no epic is a top row
 * beside the epics, as on the timeline. A parent in another project, a program's epic, does not
 * count, because it is not on this page.
 */
export function topContainers(containers: readonly CardDto[]): CardDto[] {
  const ids = new Set(containers.map((c) => c.id));
  return containers.filter((c) => c.parentId == null || !ids.has(c.parentId));
}

/** Every container holding one of `ids`, at any height, nearest first. */
export function ancestorsOf(ids: Iterable<number>, containers: readonly CardDto[]): Set<number> {
  const byId = new Map(containers.map((c) => [c.id, c]));
  const found = new Set<number>();
  for (const id of ids) {
    let parent = byId.get(id)?.parentId;
    // `found` doubles as the guard against a loop in bad data.
    while (parent != null && byId.has(parent) && !found.has(parent)) {
      found.add(parent);
      parent = byId.get(parent)!.parentId;
    }
  }
  return found;
}

/**
 * The rows to draw, top to bottom.
 *
 * - Siblings put higher levels first, then follow `sorted`.
 * - Inside an open container come its containers, then its own work.
 * - A container that does not match shows only when something inside it does, as a muted row.
 */
export function outlineRows(input: OutlineInput): OutlineRow[] {
  const { containers, sorted, matched, open, reveal, workOf, adding = false } = input;
  const position = new Map(sorted.map((c, i) => [c.id, i]));
  const shown = new Set([...matched, ...ancestorsOf(matched, containers)]);
  const children = new Map<number, CardDto[]>();
  for (const c of containers) {
    if (c.parentId != null) children.set(c.parentId, [...(children.get(c.parentId) ?? []), c]);
  }
  const order = (list: readonly CardDto[]) =>
    list
      .filter((c) => shown.has(c.id))
      .sort(
        (a, b) =>
          (b.levelRank ?? 0) - (a.levelRank ?? 0) ||
          (position.get(a.id) ?? Infinity) - (position.get(b.id) ?? Infinity) ||
          a.number - b.number,
      );

  const rows: OutlineRow[] = [];
  const visited = new Set<number>();
  const walk = (list: readonly CardDto[], depth: number, parentId: number | null) => {
    for (const card of order(list)) {
      if (visited.has(card.id)) continue;
      visited.add(card.id);
      const inner = children.get(card.id) ?? [];
      const hasChildren = inner.length > 0 || card.itemCount > 0;
      const openable = hasChildren || adding;
      const isOpen = openable && (open.has(card.id) || !!reveal?.has(card.id));
      rows.push({ kind: "container", card, depth, parentId, hasChildren, openable, open: isOpen, muted: !matched.has(card.id) });
      if (!isOpen) continue;
      walk(inner, depth + 1, card.id);
      // Work only when the container holds some directly: one whose work is all further down
      // asks for nothing.
      if (ownWork(card, inner) > 0) {
        const work = workOf(card.id);
        if (work === undefined) rows.push({ kind: "loading", depth: depth + 1, parentId: card.id });
        else for (const w of work) rows.push({ kind: "work", card: w, depth: depth + 1, parentId: card.id });
      }
      if (adding) rows.push({ kind: "add", card, depth: depth + 1, parentId: card.id });
    }
  };
  walk(topContainers(containers), 0, null);
  return rows;
}

/**
 * How much work a container holds itself, not inside its containers. The server counts a
 * container's work at any depth, each card once, under every container above it, so what its
 * children count is the rest.
 */
export function ownWork(card: CardDto, inner: readonly CardDto[]): number {
  return Math.max(0, card.itemCount - inner.reduce((sum, c) => sum + c.itemCount, 0));
}

/** One button of the depth control: the containers it opens, and the level it names. */
export interface OutlineStep {
  /** The level shown down to: a container level's rank, or 0 for work. */
  rank: number;
  open: Set<number>;
}

/**
 * The depth control, `Show: [Epics] [+ Features] [+ Work]`: the top level alone, one level more
 * at each step, then everything with its work. Built from the levels that hold something, as on
 * the timeline.
 */
export function outlineSteps(containers: readonly CardDto[]): OutlineStep[] {
  const ids = new Set(containers.map((c) => c.id));
  const holders = containers.filter((c) => c.itemCount > 0 || containers.some((x) => x.parentId === c.id && ids.has(x.id)));
  const ranks = [...new Set(holders.map((c) => c.levelRank ?? 0))].filter((r) => r > 0).sort((a, b) => b - a);
  if (ranks.length === 0) return [];
  return [...ranks, 0].map((rank) => ({
    rank,
    open: new Set(holders.filter((c) => (c.levelRank ?? 0) > rank).map((c) => c.id)),
  }));
}

/**
 * The step the open containers match exactly, if any. Only the containers that hold something
 * count, which are the ones the last step opens: an empty one open or closed changes nothing seen.
 */
export function currentStep(steps: readonly OutlineStep[], open: ReadonlySet<number>): OutlineStep | undefined {
  const holders = [...(steps.at(-1)?.open ?? [])];
  return steps.find((s) => holders.every((id) => s.open.has(id) === open.has(id)));
}
