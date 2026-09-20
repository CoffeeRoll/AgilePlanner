import { describe, expect, it } from "vitest";
import type { RequirementDto } from "./types";
import {
  defaultDescending,
  filterSortRequirements,
  type RequirementBrowseOptions,
} from "./requirementBrowse";

function requirement(r: Partial<RequirementDto> & { id: number; number: number }): RequirementDto {
  return {
    projectId: 1,
    refCode: `REQ-${r.number}`,
    title: "",
    body: "",
    status: "draft",
    createdAt: "2026-01-01T00:00:00Z",
    updatedAt: "2026-01-01T00:00:00Z",
    createdByName: "x",
    linkCount: 0,
    ...r,
  };
}

const opts = (o: Partial<RequirementBrowseOptions>): RequirementBrowseOptions => ({
  search: "",
  status: "",
  coverage: "all",
  sort: "updated",
  descending: true,
  ...o,
});

const ids = (rs: RequirementDto[]) => rs.map((r) => r.id);

describe("filterSortRequirements", () => {
  const a = requirement({
    id: 1, number: 3, title: "Login with SSO", body: "Users authenticate via the corporate IdP",
    status: "approved", linkCount: 4, updatedAt: "2026-08-03T00:00:00Z",
  });
  const b = requirement({
    id: 2, number: 7, title: "Audit trail", body: "Every state change is recorded",
    status: "draft", linkCount: 0, updatedAt: "2026-08-04T00:00:00Z",
  });
  const c = requirement({
    id: 3, number: 9, title: "Export CSV", body: "Reports download as spreadsheets",
    status: "implemented", linkCount: 2, updatedAt: "2026-07-28T00:00:00Z",
  });
  const all = [a, b, c];

  it("searches ref, title, and body", () => {
    expect(ids(filterSortRequirements(all, opts({ search: "REQ-9" })))).toEqual([3]);
    expect(ids(filterSortRequirements(all, opts({ search: "audit" })))).toEqual([2]);
    // Body text is searched - the detail lives there.
    expect(ids(filterSortRequirements(all, opts({ search: "corporate idp" })))).toEqual([1]);
  });

  it("filters by status", () => {
    expect(ids(filterSortRequirements(all, opts({ status: "draft" })))).toEqual([2]);
    expect(ids(filterSortRequirements(all, opts({ status: "approved" })))).toEqual([1]);
  });

  it("filters by coverage", () => {
    // "none" is the not-implemented bucket: no graph links at all.
    expect(ids(filterSortRequirements(all, opts({ coverage: "none" })))).toEqual([2]);
    // "linked" keeps the rest, still in updated-descending order.
    expect(ids(filterSortRequirements(all, opts({ coverage: "linked" })))).toEqual([1, 3]);
  });

  it("sorts by updated descending by default", () => {
    expect(ids(filterSortRequirements(all, opts({})))).toEqual([2, 1, 3]);
  });

  it("sorts by links and flips with the descending flag", () => {
    expect(ids(filterSortRequirements(all, opts({ sort: "links", descending: false })))).toEqual([2, 3, 1]);
    expect(ids(filterSortRequirements(all, opts({ sort: "links", descending: true })))).toEqual([1, 3, 2]);
  });

  it("sorts by title ascending", () => {
    expect(ids(filterSortRequirements(all, opts({ sort: "title", descending: false })))).toEqual([2, 3, 1]);
  });

  it("sorts by status in lifecycle order, not alphabetically", () => {
    // draft -> in-review -> approved -> implemented -> obsolete
    expect(ids(filterSortRequirements(all, opts({ sort: "status", descending: false })))).toEqual([2, 1, 3]);
  });

  it("combines filters", () => {
    expect(ids(filterSortRequirements(all, opts({ search: "e", status: "approved", coverage: "linked" })))).toEqual([1]);
  });
});

describe("defaultDescending", () => {
  it("defaults text columns ascending, everything else descending", () => {
    expect(defaultDescending("title")).toBe(false);
    expect(defaultDescending("status")).toBe(false);
    expect(defaultDescending("ref")).toBe(true);
    expect(defaultDescending("links")).toBe(true);
    expect(defaultDescending("updated")).toBe(true);
  });
});
