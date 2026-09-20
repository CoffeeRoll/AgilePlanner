import { describe, expect, it } from "vitest";
import { ascendingOn, descendingOn } from "./browse";
import { defaultDescending as sprintDefault, type SprintSortKey } from "./sprintBrowse";
import { defaultDescending as epicDefault, type EpicSortKey } from "./epicBrowse";
import { defaultDescending as requirementDefault, type RequirementSortKey } from "./requirementBrowse";
import { defaultDescending as testPlanDefault, type PlanSortKey } from "./testPlanBrowse";
import { defaultDescending as archiveDefault, type ArchiveSortKey } from "./archiveBrowse";
import { defaultDescending as workItemDefault, type WorkItemSortKey } from "./workItemBrowse";

/**
 * Which way each column sorts the first time you click it.
 *
 * Nothing covered this. Six modules each exported a `defaultDescending` and every one of them was
 * untested: flipping `sprintBrowse`'s rule and `workItemBrowse`'s rule left the whole 191-test
 * suite green. That was discovered while consolidating them onto a shared convention
 * (Specs/CodeQualityReview.md C2), which means the consolidation itself was unverifiable until
 * this file existed.
 *
 * The tables below are the behaviour as it shipped, written out per key rather than derived, so
 * that a change to a rule has to be made here too and is visible as a product decision.
 */

const sprint: Record<SprintSortKey, boolean> = {
  start: true,
  end: true,
  name: false,
  progress: true,
  items: true,
};

const epic: Record<EpicSortKey, boolean> = {
  due: false,
  ref: false,
  title: false,
  progress: true,
  items: true,
  updated: true,
};

const requirement: Record<RequirementSortKey, boolean> = {
  ref: true,
  title: false,
  status: false,
  links: true,
  updated: true,
};

const testPlan: Record<PlanSortKey, boolean> = {
  ref: true,
  title: false,
  status: false,
  steps: true,
  lastrun: true,
  updated: true,
};

const archive: Record<ArchiveSortKey, boolean> = {
  when: true,
  ref: false,
  title: false,
  points: true,
  assignee: false,
};

const workItem: Record<WorkItemSortKey, boolean> = {
  order: false,
  ref: false,
  title: false,
  state: false,
  points: true,
  assignee: false,
};

/**
 * `Record<K, boolean>` is what makes these tables worth writing: adding a sort key to any module
 * without deciding its direction is a compile error here, not a column that silently picks one.
 */
describe.each([
  ["sprintBrowse", sprintDefault as (k: string) => boolean, sprint as Record<string, boolean>],
  ["epicBrowse", epicDefault as (k: string) => boolean, epic as Record<string, boolean>],
  ["requirementBrowse", requirementDefault as (k: string) => boolean, requirement as Record<string, boolean>],
  ["testPlanBrowse", testPlanDefault as (k: string) => boolean, testPlan as Record<string, boolean>],
  ["archiveBrowse", archiveDefault as (k: string) => boolean, archive as Record<string, boolean>],
  ["workItemBrowse", workItemDefault as (k: string) => boolean, workItem as Record<string, boolean>],
])("%s defaultDescending", (_name, fn, table) => {
  it.each(Object.entries(table))("%s -> descending=%s", (key, expected) => {
    expect(fn(key)).toBe(expected);
  });
});

/**
 * The convention itself. Text ascends because A-Z is how you read a name; amounts and dates
 * descend because most recent and biggest first is what you want from them.
 */
describe("the shared convention", () => {
  it("ascendingOn descends on everything it was not given", () => {
    const f = ascendingOn<string>(["title", "name"]);
    expect(f("title")).toBe(false);
    expect(f("name")).toBe(false);
    expect(f("points")).toBe(true);
    expect(f("anything-else")).toBe(true);
  });

  it("descendingOn descends on only what it was given", () => {
    const f = descendingOn<string>(["points"]);
    expect(f("points")).toBe(true);
    expect(f("title")).toBe(false);
  });

  it("an empty list means every column ascends, or every column descends", () => {
    expect(ascendingOn<string>([])("anything")).toBe(true);
    expect(descendingOn<string>([])("anything")).toBe(false);
  });

  /** Text ascending is the half people notice when it is wrong, so it is pinned across all six. */
  it("every module ascends on its title-like column", () => {
    expect(sprintDefault("name")).toBe(false);
    expect(epicDefault("title")).toBe(false);
    expect(requirementDefault("title")).toBe(false);
    expect(testPlanDefault("title")).toBe(false);
    expect(archiveDefault("title")).toBe(false);
    expect(workItemDefault("title")).toBe(false);
  });
});
