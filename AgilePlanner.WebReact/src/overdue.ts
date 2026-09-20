import { parseDay, startOfDay } from "./components/timeline/dates";

/**
 * Behind schedule: past due, and neither closed nor fully done. An item due *today* is not yet
 * overdue.
 *
 * The single definition of "late" in the client. The timeline's `isOverdue()` and the Epics page ask
 * the same question about different shapes, and two definitions that disagree would be worse than
 * either alone - a card flagged red on one page and fine on another teaches people to distrust both.
 * Mirrors `ProgramPlanning.IsOverdue` on the server.
 */
export function isOverdueOn(
  dueDate: string | null | undefined,
  closed: boolean,
  progress: { done: number; total: number } | null | undefined,
  today: Date = startOfDay(new Date()),
): boolean {
  if (closed) return false;
  if (progress && progress.total > 0 && progress.done === progress.total) return false;
  return dueDate != null && parseDay(dueDate) < today;
}
