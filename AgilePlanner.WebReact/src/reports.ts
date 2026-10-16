import type { CardDto, SprintDto, SprintScopeEventDto } from "./types";
import { formatDate } from "./format";
import { parseDay } from "./components/timeline/dates";

/** What the charts measure: story points, or the number of tasks. */
export type Measure = "points" | "tasks";

export interface BurnSeries {
  labels: string[]; // per-day x-axis labels
  total: number; // final committed scope (points or task count)
  ideal: number[]; // ideal remaining
  remaining: number[]; // actual remaining (burndown)
  completed: number[]; // cumulative completed (burnup)
  scope: number[]; // scope as of each day - rises when work is added mid-sprint (burnup top line)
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
  // captured scope of 0 - fall back to the live card sum so those reports self-heal once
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
 * When scope events exist they drive the scope line exactly; otherwise it falls back to
 * approximating from card creation dates.
 */
export function buildBurn(
  sprint: SprintDto,
  cards: CardDto[],
  measure: Measure,
  scopeEvents: SprintScopeEventDto[] = [],
): BurnSeries | null {
  if (!sprint.startDate || !sprint.endDate) return null;
  const start = parseDay(sprint.startDate);
  const end = parseDay(sprint.endDate);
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

  // Scope as of each day. With a recorded event log (cards added/removed while the sprint
  // was ACTIVE) the line is exact: the baseline is today's scope minus the net of every
  // event (so work planned in before activation is included), and each day applies the
  // events up to that day - snapshots, so later edits/deletes can't rewrite history. The
  // last day folds in any out-of-window events so the line always ends at today's truth.
  // Without events (pre-tracking sprints), approximate from card creation dates: a card
  // counts once its creation day has arrived.
  const eventDelta = (e: SprintScopeEventDto) =>
    (e.added ? 1 : -1) * (measure === "points" ? e.storyPoints ?? 0 : 1);
  const currentScope = cards.reduce((s, c) => s + weight(c, measure), 0);
  const baseline = currentScope - scopeEvents.reduce((s, e) => s + eventDelta(e), 0);
  const scope = days.map((day, i) => {
    const endOfDay = new Date(day);
    endOfDay.setHours(23, 59, 59, 999);
    if (scopeEvents.length > 0) {
      return (
        baseline +
        scopeEvents.reduce((s, e) => s + (new Date(e.occurredAt) <= endOfDay || i === n - 1 ? eventDelta(e) : 0), 0)
      );
    }
    return cards.reduce(
      (s, c) => s + (new Date(c.createdAt) <= endOfDay || i === n - 1 ? weight(c, measure) : 0),
      0,
    );
  });

  return {
    labels: days.map((d) => formatDate(d, "monthDay")),
    total,
    // Smooth ideal line; the chart formats tick/tooltip values as integers.
    ideal: days.map((_, i) => (n <= 1 ? 0 : total * (1 - i / (n - 1)))),
    remaining: cumulativeDone.map((done) => total - done),
    completed: cumulativeDone,
    scope,
  };
}
