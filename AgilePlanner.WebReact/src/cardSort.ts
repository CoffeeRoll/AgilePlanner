import type { CardDto } from "./types";
import { parseDay } from "./components/timeline/dates";

/**
 * Display-only ordering for the planning columns. This is a pure view concern - the server's
 * rank (the manual drag order) is never written or read differently because of it, so
 * switching back to "default" restores exactly the order the backlog/sprint/epic had.
 */
export type CardSort = "default" | "priority" | "dueDate";

/**
 * Each holds a catalog key, translated where it is shown. Named labelKey so that code still
 * reading `.label` stops compiling instead of showing a key.
 */
export const CARD_SORTS = [
  { value: "default", labelKey: "planning.sort.default" },
  { value: "priority", labelKey: "planning.sort.priority" },
  { value: "dueDate", labelKey: "planning.sort.dueDate" },
] as const satisfies readonly { value: CardSort; labelKey: string }[];

export const isCardSort = (v: string | null): v is CardSort =>
  CARD_SORTS.some((s) => s.value === v);

/**
 * Sorts a copy of `cards` for display. "default" returns the input order untouched - the
 * server already ranked it. Cards missing the sort field always sink to the bottom rather
 * than sorting as zero, so an unprioritized or undated item never outranks a real value.
 */
export function sortCards(cards: CardDto[], sort: CardSort): CardDto[] {
  if (sort === "default") return cards;

  const key = (c: CardDto): number | null =>
    sort === "priority"
      ? c.priority ?? null
      : c.dueDate
        ? parseDay(c.dueDate).getTime()
        : null;

  // Higher priority first (5 = Very high); soonest due date first.
  const direction = sort === "priority" ? -1 : 1;

  return [...cards].sort((a, b) => {
    const ka = key(a);
    const kb = key(b);
    if (ka == null && kb == null) return 0;
    if (ka == null) return 1;
    if (kb == null) return -1;
    if (ka !== kb) return (ka - kb) * direction;
    return 0; // ties keep their incoming (server-ranked) order - Array.sort is stable
  });
}
