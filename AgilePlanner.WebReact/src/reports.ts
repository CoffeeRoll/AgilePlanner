import type { CardDto, SprintDto } from "./types";

export interface BurnSeries {
  labels: string[]; // per-day x-axis labels
  total: number; // committed scope
  ideal: number[]; // ideal remaining
  remaining: number[]; // actual remaining (burndown)
  completed: number[]; // cumulative completed (burnup)
}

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

/** Total committed points: the captured scope for a completed sprint, else the sum of current cards. */
export function sprintTotalPoints(sprint: SprintDto, cards: CardDto[]): number {
  // `||` (not ??) on purpose: sprints completed while points were being wiped by a bug have a
  // captured scope of 0 — fall back to the live card sum so those reports self-heal once
  // points are (re-)entered on the cards.
  return sprint.committedPoints || cards.reduce((s, c) => s + (c.storyPoints ?? 0), 0);
}

export function completedPoints(cards: CardDto[]): number {
  return cards.reduce((s, c) => s + (c.completedAt ? c.storyPoints ?? 0 : 0), 0);
}

/**
 * Builds burndown/burnup series over the sprint's date range from each card's completion time.
 * Returns null if the sprint has no start/end dates (nothing to plot against a timeline).
 */
export function buildBurn(sprint: SprintDto, cards: CardDto[]): BurnSeries | null {
  if (!sprint.startDate || !sprint.endDate) return null;
  const start = new Date(sprint.startDate);
  const end = new Date(sprint.endDate);
  if (end < start) return null;

  const total = sprintTotalPoints(sprint, cards);
  const days = dayRange(start, end);
  const n = days.length;

  const cumulativeDone = days.map((day) => {
    const endOfDay = new Date(day);
    endOfDay.setHours(23, 59, 59, 999);
    return cards.reduce(
      (s, c) => s + (c.completedAt && new Date(c.completedAt) <= endOfDay ? c.storyPoints ?? 0 : 0),
      0,
    );
  });

  return {
    labels: days.map((d) => d.toLocaleDateString(undefined, { month: "short", day: "numeric" })),
    total,
    ideal: days.map((_, i) => (n <= 1 ? 0 : Math.round(total * (1 - i / (n - 1)) * 10) / 10)),
    remaining: cumulativeDone.map((done) => total - done),
    completed: cumulativeDone,
  };
}
