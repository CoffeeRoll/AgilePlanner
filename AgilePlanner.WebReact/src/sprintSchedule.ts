import { SprintStatus, type SprintDto } from "./types";

/**
 * Setting up sprints on the Sprints page (Specs/SprintAndContainerPages.md section 2): what the
 * next sprint is called and when it runs, a run of several, and which sprints a new one overlaps.
 *
 * Days here are calendar days, "2027-03-17", the form a date field reads and writes. They are
 * counted in UTC so that no clock change and no time zone moves a sprint by a day. A sprint's
 * stored dates are midnight UTC of the day picked (EditSprintDialog), so their first ten
 * characters are that day.
 */

/** A sprint about to be created: its name and the days it runs, or no days at all. */
export interface PlannedSprint {
  name: string;
  start: string | null;
  end: string | null;
}

/**
 * How long a sprint runs when there is no earlier one to copy: two weeks. A length counts a
 * sprint's first and last day, so two weeks from a Monday ends on the second Sunday and the next
 * sprint starts on a Monday again. Counting from start to end instead would move every sprint in a
 * run a weekday later than the one before.
 */
export const DEFAULT_SPRINT_DAYS = 14;

/** The most sprints "Plan several..." creates in one go. A quarter of weekly sprints. */
export const MAX_SPRINT_RUN = 12;

const DAY_MS = 86_400_000;
const atMidnight = (day: string) => Date.parse(`${day}T00:00:00Z`);

/** `day` moved by `n` days. */
export const addDays = (day: string, n: number): string => new Date(atMidnight(day) + n * DAY_MS).toISOString().slice(0, 10);

/** Days from `start` to `end`: 14 for the 3rd to the 17th. A sprint's length is one more. */
export const daysBetween = (start: string, end: string): number => Math.round((atMidnight(end) - atMidnight(start)) / DAY_MS);

const dayOf = (stored?: string | null): string | null => (stored ? stored.slice(0, 10) : null);

/** How many days a sprint runs, its first and last included: 14 for the 1st to the 14th. */
export const sprintLength = (start: string, end: string): number => Math.max(1, daysBetween(start, end) + 1);

/** The sprint the next one follows: the one that ends last, and the newest of any that tie. */
const lastDated = (sprints: SprintDto[]): SprintDto | undefined =>
  sprints
    .filter((s) => s.startDate && s.endDate)
    .sort((a, b) => (dayOf(b.endDate) ?? "").localeCompare(dayOf(a.endDate) ?? "") || b.id - a.id)[0];

/** The last run of digits in a name, which is the number a series counts by. */
const LAST_NUMBER = /(\d+)(?!.*\d)/;

/**
 * The name after `previous` in its series, and never a name a sprint already has.
 *
 * The last number in the name goes up by one, keeping any leading zeros: "Sprint 27" is followed
 * by "Sprint 28", "PI 3.4" by "PI 3.5" and "Sprint 09" by "Sprint 10". A name with no number in it
 * starts the project's own series, `fallback(n)`, counted from the number of sprints. Names are
 * compared without case, since two sprints called "sprint 4" and "Sprint 4" read as one.
 */
export function nextName(previous: string | undefined, names: string[], fallback: (n: number) => string): string {
  const taken = new Set(names.map((n) => n.trim().toLowerCase()));
  const free = (name: string) => !taken.has(name.toLowerCase());
  const match = previous ? LAST_NUMBER.exec(previous) : null;
  if (previous && match) {
    const digits = match[1];
    for (let n = Number(digits) + 1; ; n++) {
      const candidate =
        previous.slice(0, match.index) + String(n).padStart(digits.length, "0") + previous.slice(match.index + digits.length);
      if (free(candidate)) return candidate;
    }
  }
  for (let n = names.length + 1; ; n++) {
    const candidate = fallback(n);
    if (free(candidate)) return candidate;
  }
}

/** The sprint a series names itself after: the one that ends last, or else the newest. */
const namedAfter = (sprints: SprintDto[]): SprintDto | undefined =>
  lastDated(sprints) ?? [...sprints].sort((a, b) => b.id - a.id)[0];

/**
 * The sprint "New sprint" offers: named after the latest, starting the day after the last one
 * ends, and as long as it was.
 *
 * - It starts today rather than in the past, when the last sprint ended before today, or when no
 *   sprint has dates.
 * - Its length is copied from the sprint that ends last, so a project on one-week sprints gets
 *   one-week sprints. With nothing to copy, two weeks.
 */
export function nextSprint(sprints: SprintDto[], today: string, fallback: (n: number) => string): PlannedSprint {
  const previous = lastDated(sprints);
  const afterPrevious = previous ? addDays(dayOf(previous.endDate)!, 1) : today;
  const start = afterPrevious > today ? afterPrevious : today;
  const length = previous ? sprintLength(dayOf(previous.startDate)!, dayOf(previous.endDate)!) : DEFAULT_SPRINT_DAYS;
  return {
    name: nextName(namedAfter(sprints)?.name, sprints.map((s) => s.name), fallback),
    start,
    end: addDays(start, length - 1),
  };
}

/**
 * `count` sprints back to back, the first starting on `start`, each `length` days long counting
 * its first and last day, and each starting the day after the one before it ends. The names
 * follow on from the latest sprint, as "New sprint" names one, and from each other.
 */
export function sprintRun(
  sprints: SprintDto[],
  start: string,
  length: number,
  count: number,
  fallback: (n: number) => string,
): PlannedSprint[] {
  const run: PlannedSprint[] = [];
  const names = sprints.map((s) => s.name);
  let previous = namedAfter(sprints)?.name;
  let from = start;
  for (let i = 0; i < count; i++) {
    const name = nextName(previous, names, fallback);
    const end = addDays(from, length - 1);
    run.push({ name, start: from, end });
    names.push(name);
    previous = name;
    from = addDays(end, 1);
  }
  return run;
}

/**
 * The open sprints whose days overlap `start` to `end`. Several sprints may run at once
 * (`SprintService.ActivateAsync`), so this is a warning and not a rule: two sprints over the same
 * days are usually a slip. Sharing a single boundary day is not counted, because a sprint that
 * ends on the 17th and one that starts that day is how many teams write a cadence. Completed
 * sprints are history, and a sprint with no dates overlaps nothing.
 */
export function overlapping(start: string | null, end: string | null, sprints: SprintDto[]): SprintDto[] {
  if (!start || !end) return [];
  return sprints.filter((s) => {
    const from = dayOf(s.startDate);
    const to = dayOf(s.endDate);
    return s.status !== SprintStatus.Completed && from != null && to != null && start < to && from < end;
  });
}
