import type { TestPlanDto } from "./types";
import { PLAN_STATUSES } from "./testPlanStatus";
import { ascendingOn } from "./browse";

export type LastRunFilter = "all" | "passing" | "failing" | "never";
export type PlanSortKey = "ref" | "title" | "status" | "steps" | "lastrun" | "updated";

export interface PlanBrowseOptions {
  search: string;
  /** Plan status value, or "" for any. */
  status: string;
  lastRun: LastRunFilter;
  sort: PlanSortKey;
  descending: boolean;
}

/** Text columns default to ascending; numeric/date columns to descending. */
export const defaultDescending = ascendingOn<PlanSortKey>(["title", "status"]);

const statusRank = (s: string) => {
  const i = PLAN_STATUSES.findIndex((x) => x.value === s);
  return i < 0 ? PLAN_STATUSES.length : i;
};

/** The browse list's filter + sort, extracted so it's pure and testable. Sort is defined as an
 * ascending comparator per column, flipped by the descending flag, with a stable tiebreak on the
 * plan number. */
export function filterSortPlans(plans: TestPlanDto[], o: PlanBrowseOptions): TestPlanDto[] {
  const q = o.search.trim().toLowerCase();
  const asc = (a: TestPlanDto, b: TestPlanDto): number => {
    switch (o.sort) {
      case "ref":
        return a.number - b.number;
      case "title":
        return a.title.localeCompare(b.title);
      case "status":
        return statusRank(a.status) - statusRank(b.status);
      case "steps":
        return a.stepCount - b.stepCount;
      case "lastrun":
        return (a.lastRunAt ? Date.parse(a.lastRunAt) : 0) - (b.lastRunAt ? Date.parse(b.lastRunAt) : 0);
      default:
        return Date.parse(a.updatedAt) - Date.parse(b.updatedAt);
    }
  };
  const dir = o.descending ? -1 : 1;
  return plans
    .filter((t) => {
      if (q && !`${t.refCode} ${t.title} ${t.body}`.toLowerCase().includes(q)) return false;
      if (o.status && t.status !== o.status) return false;
      if (o.lastRun === "passing" && t.lastRunStatus !== "passed") return false;
      if (o.lastRun === "failing" && t.lastRunStatus !== "failed") return false;
      if (o.lastRun === "never" && t.runCount !== 0) return false;
      return true;
    })
    .sort((a, b) => dir * (asc(a, b) || a.number - b.number));
}
