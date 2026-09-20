/**
 * The one thing every browse module agrees on: which way a column sorts when you first click it.
 *
 * The convention is that text ascends and amounts descend. A-Z is how you read a name, and most
 * recent or biggest first is what you want from a date, a count or a points total. Picking a
 * column and then immediately flipping it means the default was wrong.
 *
 * `sprintBrowse`, `epicBrowse`, `requirementBrowse`, `testPlanBrowse`, `workItemBrowse` and
 * `archiveBrowse` each exported their own `defaultDescending` (Specs/CodeQualityReview.md C2).
 * They were never the same function - each names its own columns - so what is shared here is the
 * convention and not a body. Writing it once is what makes a DEPARTURE from it legible: `epicBrowse`
 * ascends on "due" because the soonest deadline is the interesting end of that column, and that
 * reads as a deliberate choice here in a way it could not when every module was its own rule.
 */

/** Everything descends except the columns named, which are the text-like ones. */
export function ascendingOn<K extends string>(ascending: readonly K[]) {
  return (key: K) => !ascending.includes(key);
}

/** Nothing descends except the columns named. The inverse, for modules where that is the shorter list. */
export function descendingOn<K extends string>(descending: readonly K[]) {
  return (key: K) => descending.includes(key);
}
