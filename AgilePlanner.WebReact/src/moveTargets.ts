import { canParent } from "./hierarchy";
import { cardRef } from "./labels";
import type { CardDto, CardTypeDefinitionDto } from "./types";

/**
 * Where "Move to..." may send a card (Specs/MobileLayout.md D6), one function per kind of place.
 *
 * Kept apart from the dialog that lists them because this is the part with rules in it: what a
 * card may go in, where it already is, and which columns a hard WIP limit has closed. Each surface
 * moves the card the way a drop there already does, so these answer only where to, never how.
 */

/** A place a card can be sent. */
export type MoveDestination =
  | { kind: "column"; columnId: number }
  /** A sprint, or the backlog when `sprintId` is null. */
  | { kind: "sprint"; sprintId: number | null }
  /** A container, or out of the one the card is in when `parentId` is null. */
  | { kind: "parent"; parentId: number | null };

export interface MoveTarget {
  destination: MoveDestination;
  label: string;
  /** A second line under the label: a container's ref. */
  detail?: string;
  /** Where the card already is: listed so the reader sees it, but not offered. */
  current: boolean;
  /** Closed to this card: a column at a hard WIP limit. */
  full: boolean;
}

/** Targets under one heading: a level's containers, a project's sprints, a board's columns. */
export interface MoveGroup {
  /** Empty when the list has one group and the dialog's title already says what it is. */
  title: string;
  targets: MoveTarget[];
}

/**
 * A board's columns, in the order given. A hard WIP limit closes a column that is full, but never
 * the card's own: moving within a column is always allowed, as it is when dropping.
 */
export function columnTargets(
  columns: readonly { id: number; name: string; wipLimit?: number | null }[],
  currentColumnId: number | null,
  countIn: (columnId: number) => number,
  hardWip: boolean,
): MoveTarget[] {
  return columns.map((col) => {
    const current = col.id === currentColumnId;
    return {
      destination: { kind: "column", columnId: col.id },
      label: col.name,
      current,
      full: hardWip && !current && col.wipLimit != null && countIn(col.id) >= col.wipLimit,
    };
  });
}

/**
 * The backlog and the sprints given, in that order. A container goes into a sprint, or back to the
 * backlog, only by planning the open work under it: one that cannot be planned gets nothing, and
 * one that can is never already anywhere.
 */
export function sprintTargets(
  card: Pick<CardDto, "sprintId" | "canContainChildren" | "plannable">,
  sprints: readonly { id: number; name: string }[],
  backlogLabel: string,
): MoveTarget[] {
  if (card.canContainChildren && !card.plannable) return [];
  const at = card.canContainChildren ? undefined : (card.sprintId ?? null);
  const target = (sprintId: number | null, label: string): MoveTarget => ({
    destination: { kind: "sprint", sprintId },
    label,
    current: at === sprintId,
    full: false,
  });
  return [target(null, backlogLabel), ...sprints.map((s) => target(s.id, s.name))];
}

/**
 * The containers a card may go in, by the rule the server applies (`canParent`), one group per
 * level from the highest down, each in the order given. When the card is in one of the containers
 * given, "out of it" leads that container's level, labelled by `outLabel` for that level's rank. A
 * parent that is not among them, in a program above, is left to where it is managed.
 */
export function parentTargets(
  card: CardDto,
  containers: readonly CardDto[],
  typeOf: (c: CardDto) => CardTypeDefinitionDto | undefined,
  levelTitle: (rank: number) => string,
  outLabel: (rank: number) => string,
): MoveGroup[] {
  const child = typeOf(card);
  if (!child) return [];
  const mayJoin = (c: CardDto) => {
    const parent = typeOf(c);
    return c.id !== card.id && !!parent && canParent(child, parent, "SameProject");
  };
  const byRank = new Map<number, MoveTarget[]>();
  for (const c of containers) {
    if (!mayJoin(c)) continue;
    const rank = c.levelRank ?? 0;
    byRank.set(rank, [
      ...(byRank.get(rank) ?? []),
      {
        destination: { kind: "parent", parentId: c.id },
        label: c.title,
        detail: cardRef(c),
        current: c.id === card.parentId,
        full: false,
      },
    ]);
  }

  const holder = card.parentId == null ? undefined : containers.find((c) => c.id === card.parentId);
  if (holder) {
    const rank = holder.levelRank ?? 0;
    const out: MoveTarget = {
      destination: { kind: "parent", parentId: null },
      label: outLabel(rank),
      current: false,
      full: false,
    };
    byRank.set(rank, [out, ...(byRank.get(rank) ?? [])]);
  }

  return [...byRank.entries()]
    .sort(([a], [b]) => b - a)
    .map(([rank, targets]) => ({ title: levelTitle(rank), targets }));
}
