import type { CardDto, SprintDto } from "./types";

/** What the charts measure: story points, or the number of tasks. */
export type Measure = "points" | "tasks";

export interface BurnSeries {
  labels: string[]; // per-day x-axis labels
  total: number; // final committed scope (points or task count)
  ideal: number[]; // ideal remaining
  remaining: number[]; // actual remaining (burndown)
  completed: number[]; // cumulative completed (burnup)
  scope: number[]; // scope as of each day — rises when work is added mid-sprint (burnup top line)
}

/** A card's contribution: its story points, or 1 when counting tasks. */
const weight = (c: CardDto, measure: Measure): number => (measure === "points" ? c.storyPoints ?? 0 : 1);

function dayRange(start: Date, end: Date): Date[] {
  const days: Date[] = [];
  const d = new Date(start.getFullYear(), start.getMonth(), start.getDate());
  const last = new Date(end.getFullYear(), end.getMonth(), end.getDate());
  while (d <= last) {
    days.push(new Date(d));
    d.setDate(d.getDate() + 1);
  }
  return days;
}

/** Committed scope: for points, the captured scope of a completed sprint (else the live card
 * sum); for tasks, the number of cards in the sprint. */
export function sprintTotal(sprint: SprintDto, cards: CardDto[], measure: Measure): number {
  if (measure === "tasks") return cards.length;
  // `||` (not ??) on purpose: sprints completed while points were being wiped by a bug have a
  // captured scope of 0 — fall back to the live card sum so those reports self-heal once
  // points are (re-)entered on the cards.
  return sprint.committedPoints || cards.reduce((s, c) => s + (c.storyPoints ?? 0), 0);
}

/** How much has been completed (points, or number of completed tasks). */
export function completedAmount(cards: CardDto[], measure: Measure): number {
  return cards.reduce((s, c) => s + (c.completedAt ? weight(c, measure) : 0), 0);
}

/**
 * Builds burndown/burnup series over the sprint's date range from each card's completion time.
 * Returns null if the sprint has no start/end dates (nothing to plot against a timeline).
 */
export function buildBurn(sprint: SprintDto, cards: CardDto[], measure: Measure): BurnSeries | null {
  if (!sprint.startDate || !sprint.endDate) return null;
  const start = new Date(sprint.startDate);
  const end = new Date(sprint.endDate);
  if (end < start) return null;

  const total = sprintTotal(sprint, cards, measure);
  const days = dayRange(start, end);
  const n = days.length;

  const cumulativeDone = days.map((day) => {
    const endOfDay = new Date(day);
    endOfDay.setHours(23, 59, 59, 999);
    return cards.reduce(
      (s, c) => s + (c.completedAt && new Date(c.completedAt) <= endOfDay ? weight(c, measure) : 0),
      0,
    );
  });

  // Scope as of each day: a card counts once its creation day has arrived (so work added
  // mid-sprint raises the line). Cards created before the sprint count from day one; anything
  // created after the window is folded into the last day so the line always ends at full scope.
  const scope = days.map((day, i) => {
    const endOfDay = new Date(day);
    endOfDay.setHours(23, 59, 59, 999);
    return cards.reduce(
      (s, c) => s + (new Date(c.createdAt) <= endOfDay || i === n - 1 ? weight(c, measure) : 0),
      0,
    );
  });

  return {
    labels: days.map((d) => d.toLocaleDateString(undefined, { month: "short", day: "numeric" })),
    total,
    // Smooth ideal line; the chart formats tick/tooltip values as integers.
    ideal: days.map((_, i) => (n <= 1 ? 0 : total * (1 - i / (n - 1)))),
    remaining: cumulativeDone.map((done) => total - done),
    completed: cumulativeDone,
    scope,
  };
}
