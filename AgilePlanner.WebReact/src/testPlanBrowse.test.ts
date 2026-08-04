import { describe, expect, it } from "vitest";
import type { TestPlanDto } from "./types";
import { defaultDescending, filterSortPlans, type PlanBrowseOptions } from "./testPlanBrowse";

function plan(p: Partial<TestPlanDto> & { id: number; number: number }): TestPlanDto {
  return {
    projectId: 1,
    refCode: `TST-${p.number}`,
    title: "",
    body: "",
    status: "draft",
    createdAt: "2026-01-01T00:00:00Z",
    updatedAt: "2026-01-01T00:00:00Z",
    createdByName: "x",
    stepCount: 0,
    runCount: 0,
    lastRunStatus: null,
    lastRunAt: null,
    ...p,
  };
}

const opts = (o: Partial<PlanBrowseOptions>): PlanBrowseOptions => ({
  search: "",
  status: "",
  lastRun: "all",
  sort: "updated",
  descending: true,
  ...o,
});

const ids = (plans: TestPlanDto[]) => plans.map((p) => p.id);

describe("filterSortPlans", () => {
  const a = plan({ id: 1, number: 3, title: "Login smoke", status: "ready", stepCount: 6, runCount: 2, lastRunStatus: "passed", lastRunAt: "2026-08-02T00:00:00Z", updatedAt: "2026-08-03T00:00:00Z", body: "sign in with valid creds" });
  const b = plan({ id: 2, number: 7, title: "Checkout regression", status: "in-progress", stepCount: 21, runCount: 1, lastRunStatus: "failed", lastRunAt: "2026-08-04T00:00:00Z", updatedAt: "2026-08-04T00:00:00Z" });
  const c = plan({ id: 3, number: 9, title: "Password reset", status: "draft", stepCount: 0, runCount: 0, lastRunStatus: null, lastRunAt: null, updatedAt: "2026-07-28T00:00:00Z" });
  const all = [a, b, c];

  it("searches ref, title, and body (case-insensitive)", () => {
    expect(ids(filterSortPlans(all, opts({ search: "login" })))).toEqual([1]);
    expect(ids(filterSortPlans(all, opts({ search: "TST-9" })))).toEqual([3]);
    expect(ids(filterSortPlans(all, opts({ search: "valid creds" })))).toEqual([1]);
  });

  it("filters by status", () => {
    expect(ids(filterSortPlans(all, opts({ status: "ready" })))).toEqual([1]);
  });

  it("filters by last-run outcome", () => {
    expect(ids(filterSortPlans(all, opts({ lastRun: "failing" })))).toEqual([2]);
    expect(ids(filterSortPlans(all, opts({ lastRun: "passing" })))).toEqual([1]);
    expect(ids(filterSortPlans(all, opts({ lastRun: "never" })))).toEqual([3]);
  });

  it("sorts by updated descending by default (most recent first)", () => {
    expect(ids(filterSortPlans(all, opts({})))).toEqual([2, 1, 3]);
  });

  it("sorts by steps and flips with the descending flag", () => {
    expect(ids(filterSortPlans(all, opts({ sort: "steps", descending: false })))).toEqual([3, 1, 2]);
    expect(ids(filterSortPlans(all, opts({ sort: "steps", descending: true })))).toEqual([2, 1, 3]);
  });

  it("sorts by title ascending", () => {
    expect(ids(filterSortPlans(all, opts({ sort: "title", descending: false })))).toEqual([2, 1, 3]);
  });

  it("puts never-run last when sorting by last run descending", () => {
    expect(ids(filterSortPlans(all, opts({ sort: "lastrun", descending: true })))).toEqual([2, 1, 3]);
  });
});

describe("defaultDescending", () => {
  it("is ascending for text columns, descending otherwise", () => {
    expect(defaultDescending("title")).toBe(false);
    expect(defaultDescending("status")).toBe(false);
    expect(defaultDescending("ref")).toBe(true);
    expect(defaultDescending("steps")).toBe(true);
    expect(defaultDescending("updated")).toBe(true);
  });
});
