import type { RequirementDto } from "./types";
import { REQUIREMENT_STATUSES } from "./requirementStatus";
import { ascendingOn } from "./browse";

/** "Is anything implementing/documenting this?" - the requirements analogue of a test plan's
 * last-run outcome. Backed by the requirement's reference-graph link count. */
export type CoverageFilter = "all" | "linked" | "none";
export type RequirementSortKey = "ref" | "title" | "status" | "links" | "updated";

/** Text columns default to ascending; numeric/date columns to descending. */
export const defaultDescending = ascendingOn<RequirementSortKey>(["title", "status"]);

const statusRank = (s: string) => {
  const i = REQUIREMENT_STATUSES.findIndex((x) => x.value === s);
  return i < 0 ? REQUIREMENT_STATUSES.length : i;
};

export interface RequirementBrowseOptions {
  search: string;
  /** Requirement status value, or "" for any. */
  status: string;
  coverage: CoverageFilter;
  sort: RequirementSortKey;
  descending: boolean;
}

/** The browse list's filter + sort, extracted so it's pure and testable. Sort is defined as an
 * ascending comparator per column, flipped by the descending flag, with a stable tiebreak on the
 * requirement number. */
export function filterSortRequirements(
  requirements: RequirementDto[],
  o: RequirementBrowseOptions,
): RequirementDto[] {
  const q = o.search.trim().toLowerCase();
  const asc = (a: RequirementDto, b: RequirementDto): number => {
    switch (o.sort) {
      case "ref":
        return a.number - b.number;
      case "title":
        return a.title.localeCompare(b.title);
      case "status":
        return statusRank(a.status) - statusRank(b.status);
      case "links":
        return a.linkCount - b.linkCount;
      default:
        return Date.parse(a.updatedAt) - Date.parse(b.updatedAt);
    }
  };
  const dir = o.descending ? -1 : 1;
  return requirements
    .filter((r) => {
      // Body text is where a requirement's detail lives, so it is searched too.
      if (q && !`${r.refCode} ${r.title} ${r.body}`.toLowerCase().includes(q)) return false;
      if (o.status && r.status !== o.status) return false;
      if (o.coverage === "linked" && r.linkCount === 0) return false;
      if (o.coverage === "none" && r.linkCount > 0) return false;
      return true;
    })
    .sort((a, b) => dir * (asc(a, b) || a.number - b.number));
}
