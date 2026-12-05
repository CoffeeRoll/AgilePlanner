import { describe, expect, it } from "vitest";
import {
  BACKLOG,
  PROJECT_ONLY,
  TRIAGE_TAG,
  adjustDestination,
  buildCapture,
  buildCreate,
  captureProject,
  captureProjects,
  needsTriage,
  offeredTypes,
  preselectedType,
  withoutTriage,
  type Destination,
} from "./quickAdd";
import { CardType, ProjectRole, ProjectType, type CardTypeDefinitionDto, type ProjectDto } from "./types";

/**
 * The quick-add rules (Specs/QuickAdd.md).
 *
 * These matter because the dialog offers choices the server will independently accept or silently
 * correct, and the two must agree. A type offered where the server refuses it is a dead option; a
 * destination kept where the server nulls it is a card that lands somewhere the user did not
 * choose and was not told about. Both failures are invisible at the point they happen.
 */

const type = (over: Partial<CardTypeDefinitionDto> & { type: CardType; name: string }): CardTypeDefinitionDto => ({
  color: "#000000",
  kind: "WorkItem",
  isBuiltIn: true,
  schedulable: true,
  timelineMarker: false,
  canContainChildren: false,
  rollUpCompletion: false,
  level: 0,
  checklistBlocksClose: false,
  scope: "Project",
  plannable: false,
  childrenWithinDates: false,
  allowedChildTypeIds: [],
  isRetired: false,
  ...over,
});

const TASK = type({ type: CardType.Task, name: "Task" });
const BUG = type({ type: CardType.Bug, name: "Bug" });
const STORY = type({ type: CardType.Story, name: "Story" });
const EPIC = type({
  type: CardType.Epic, name: "Epic", kind: "Container",
  schedulable: false, canContainChildren: true, rollUpCompletion: true, level: 2,
});
const PROGRAM_EPIC = type({
  type: CardType.ProgramEpic, name: "Program Epic", kind: "Container", scope: "Program",
  schedulable: false, canContainChildren: true, rollUpCompletion: true, level: 3,
});
const MILESTONE = type({
  type: CardType.Milestone, name: "Milestone", kind: "Marker", scope: "Both",
  schedulable: false, timelineMarker: true, level: null,
});
const SUBTASK = type({ type: CardType.Subtask, name: "Subtask", isRetired: true });
const SPIKE = type({ type: 42 as CardType, name: "Spike", isBuiltIn: false });

const ALL = [TASK, BUG, STORY, EPIC, PROGRAM_EPIC, MILESTONE, SUBTASK, SPIKE];

const names = (types: CardTypeDefinitionDto[]) => types.map((t) => t.name);

const SPRINT: Destination = { kind: "sprint", sprintId: 7, label: "Sprint 4" };
const IN_EPIC: Destination = { kind: "epic", epicId: 9, label: "Checkout" };
const CELL: Destination = {
  kind: "boardCell", boardId: 1, columnId: 2, swimlaneId: 3,
  assignedUserId: null, sprintId: 7, label: "In Progress",
};

// ---- which types are offered ---------------------------------------------------------------

describe("offeredTypes", () => {
  it("offers work items, containers and custom types in an ordinary project", () => {
    expect(names(offeredTypes(ALL, ProjectType.Kanban)))
      .toEqual(["Task", "Bug", "Story", "Epic", "Milestone", "Spike"]);
  });

  /** The server refuses a ProgramEpic outside a program, so offering one is a dead option. */
  it("never offers a Program Epic outside a program", () => {
    expect(names(offeredTypes(ALL, ProjectType.Scrum))).not.toContain("Program Epic");
  });

  it("never offers a type the project has hidden", () => {
    expect(names(offeredTypes([TASK, { ...STORY, isHidden: true }], ProjectType.Kanban))).toEqual(["Task"]);
  });

  /** A retired type cannot be chosen for a new card. Subtasks became checklist lines. */
  it("never offers a retired type", () => {
    for (const p of [ProjectType.Kanban, ProjectType.Scrum, ProjectType.Program]) {
      expect(names(offeredTypes(ALL, p))).not.toContain("Subtask");
    }
  });

  /**
   * A program plans only program-level work: the types whose scope includes programs. A custom
   * type is made in a project and scoped to projects, so it is not offered there.
   */
  it("offers only the program-scoped types in a program, and no project types", () => {
    expect(names(offeredTypes(ALL, ProjectType.Program))).toEqual(["Program Epic", "Milestone"]);
  });

  it("returns nothing when the project has no types at all", () => {
    expect(offeredTypes([], ProjectType.Kanban)).toEqual([]);
  });
});

// ---- what a type does to the destination -----------------------------------------------------

describe("adjustDestination", () => {
  it("leaves a schedulable type wherever it was put", () => {
    for (const d of [BACKLOG, SPRINT, IN_EPIC, CELL]) {
      expect(adjustDestination(BUG, d)).toEqual({ destination: d, note: null });
    }
  });

  /** The rule the design rests on: the user is told, rather than shown a gap where Epic was. */
  it("moves a container out of a sprint and says why", () => {
    const { destination, note } = adjustDestination(EPIC, SPRINT);
    expect(destination).toEqual(BACKLOG);
    expect(note).toContain("Epic");
    expect(note).toContain("backlog");
  });

  it("moves a container out of a board cell too", () => {
    expect(adjustDestination(EPIC, CELL).destination).toEqual(BACKLOG);
  });

  /** An epic inside an epic: the server nulls the parent, so the dialog must not imply otherwise. */
  it("moves a container out of an epic", () => {
    const { destination, note } = adjustDestination(EPIC, IN_EPIC);
    expect(destination).toEqual(BACKLOG);
    expect(note).not.toBeNull();
  });

  it("leaves a container in the backlog alone", () => {
    expect(adjustDestination(EPIC, BACKLOG)).toEqual({ destination: BACKLOG, note: null });
  });

  /** A marker is dates, not work: no column, no sprint, no parent. */
  it("takes a marker out of every bucket", () => {
    for (const d of [BACKLOG, SPRINT, IN_EPIC, CELL]) {
      const { destination, note } = adjustDestination(MILESTONE, d);
      expect(destination).toEqual(PROJECT_ONLY);
      expect(note).toContain("timeline");
    }
  });

  it("does not re-announce a marker that is already unplaced", () => {
    expect(adjustDestination(MILESTONE, PROJECT_ONLY)).toEqual({
      destination: PROJECT_ONLY, note: null,
    });
  });

  /** Switching back from a marker to real work must not leave the card unplaced. */
  it("returns real work to the backlog when it follows a marker", () => {
    expect(adjustDestination(BUG, PROJECT_ONLY)).toEqual({ destination: BACKLOG, note: null });
  });

  /** A custom container gets the same treatment as a built-in one; nothing is keyed on type ids. */
  it("treats a custom non-schedulable type as a container", () => {
    const customContainer = type({
      type: 43 as CardType, name: "Initiative", isBuiltIn: false,
      kind: "Container", schedulable: false, canContainChildren: true, level: 20,
    });
    const { destination, note } = adjustDestination(customContainer, SPRINT);
    expect(destination).toEqual(BACKLOG);
    expect(note).toContain("Initiative");
  });

  it("does nothing while the type list is still loading", () => {
    expect(adjustDestination(undefined, SPRINT)).toEqual({ destination: SPRINT, note: null });
  });
});

// ---- which type is preselected ---------------------------------------------------------------

describe("preselectedType", () => {
  const offered = offeredTypes(ALL, ProjectType.Kanban);

  /** The whole replacement for the removed project setting. */
  it("reuses what this user last created here", () => {
    expect(preselectedType(CardType.Bug, offered)).toBe(CardType.Bug);
  });

  it("remembers a custom type just the same", () => {
    expect(preselectedType(42 as CardType, offered)).toBe(42);
  });

  it("falls back to the lowest-level schedulable type when nothing is stored", () => {
    expect(preselectedType(null, offered)).toBe(CardType.Task);
  });

  /** A stored type that was deleted, or that this project never had, must not strand the dialog. */
  it("ignores a stored type the project does not offer", () => {
    expect(preselectedType(999 as CardType, offered)).toBe(CardType.Task);
  });

  it("ignores a stored type that is real but not offered here", () => {
    expect(preselectedType(CardType.ProgramEpic, offered)).toBe(CardType.Task);
  });

  /** A program has no schedulable type at all, so the fallback has to keep going. */
  it("falls back to the first type when none is schedulable", () => {
    const program = offeredTypes(ALL, ProjectType.Program);
    expect(preselectedType(null, program)).toBe(CardType.ProgramEpic);
  });

  it("prefers work over a container or a marker listed before it", () => {
    expect(preselectedType(null, [EPIC, MILESTONE, BUG, TASK])).toBe(CardType.Bug);
  });

  it("survives a project whose types are all custom", () => {
    expect(preselectedType(null, [SPIKE])).toBe(42);
  });

  it("returns null when there is nothing to pick", () => {
    expect(preselectedType(CardType.Task, [])).toBeNull();
  });
});

// ---- the payload -----------------------------------------------------------------------------

describe("buildCreate", () => {
  it("sends only a project, title and type for the backlog", () => {
    expect(buildCreate(1, "  Fix login  ", CardType.Bug, BACKLOG)).toEqual({
      projectId: 1, title: "Fix login", type: CardType.Bug,
    });
  });

  it("carries the sprint", () => {
    expect(buildCreate(1, "x", CardType.Task, SPRINT).sprintId).toBe(7);
  });

  it("carries the epic", () => {
    expect(buildCreate(1, "x", CardType.Task, IN_EPIC).epicId).toBe(9);
  });

  /** The board's context is the part most easily lost, so every piece of it is pinned. */
  it("carries the whole board cell", () => {
    expect(buildCreate(1, "x", CardType.Task, CELL)).toMatchObject({
      boardId: 1, columnId: 2, swimlaneId: 3, assignedUserId: null, sprintId: 7,
    });
  });

  it("carries an assignee lane instead of a swimlane", () => {
    const lane: Destination = { ...CELL, swimlaneId: null, assignedUserId: "u-1" };
    expect(buildCreate(1, "x", CardType.Task, lane)).toMatchObject({
      swimlaneId: null, assignedUserId: "u-1",
    });
  });

  it("omits a blank description rather than sending an empty string", () => {
    expect(buildCreate(1, "x", CardType.Task, BACKLOG, "   ")).not.toHaveProperty("description");
  });

  it("trims a description that has one", () => {
    expect(buildCreate(1, "x", CardType.Task, BACKLOG, "  why  ").description).toBe("why");
  });

  it("places nothing for a marker", () => {
    const body = buildCreate(1, "v2 ship", CardType.Milestone, PROJECT_ONLY);
    expect(body).toEqual({ projectId: 1, title: "v2 ship", type: CardType.Milestone });
  });
});

describe("capture", () => {
  it("lands in the backlog with the triage tag and nothing else", () => {
    expect(buildCapture(4, "  Login times out on 4G  ", CardType.Bug)).toEqual({
      projectId: 4, title: "Login times out on 4G", type: CardType.Bug, tags: [TRIAGE_TAG],
    });
  });

  it("keeps a description, trimmed", () => {
    expect(buildCapture(4, "x", CardType.Task, "  seen twice  ").description).toBe("seen twice");
  });

  /** D9's "nothing else" rule, pinned against the field that drifts in later. */
  it("sends no placement, estimate, assignee or date", () => {
    const body = buildCapture(4, "x", CardType.Task, "why");
    expect(Object.keys(body).sort()).toEqual(["description", "projectId", "tags", "title", "type"]);
  });

  it("places nothing for a marker either", () => {
    expect(buildCapture(4, "v2", CardType.Milestone)).toEqual({
      projectId: 4, title: "v2", type: CardType.Milestone, tags: [TRIAGE_TAG],
    });
  });
});

describe("needsTriage and withoutTriage", () => {
  it("finds the tag in any case", () => {
    expect(needsTriage(["ui", "Needs-Triage"])).toBe(true);
  });

  it("is false without it, or without tags at all", () => {
    expect(needsTriage(["ui"])).toBe(false);
    expect(needsTriage([])).toBe(false);
    expect(needsTriage(null)).toBe(false);
    expect(needsTriage(undefined)).toBe(false);
  });

  it("does not match a tag that only contains the word", () => {
    expect(needsTriage(["needs-triage-later"])).toBe(false);
  });

  it("removes every spelling and keeps the rest in order", () => {
    expect(withoutTriage(["b", "NEEDS-TRIAGE", "a", "needs-triage"])).toEqual(["b", "a"]);
  });
});

describe("captureProject", () => {
  const project = (id: number, myRole: ProjectRole | null): ProjectDto =>
    ({ id, name: `P${id}`, myRole }) as ProjectDto;
  const projects = [
    project(1, ProjectRole.Observer),
    project(2, ProjectRole.Member),
    project(3, ProjectRole.Admin),
    project(4, null),
  ];

  it("offers only the projects the user can edit", () => {
    expect(captureProjects(projects).map((p) => p.id)).toEqual([2, 3]);
  });

  it("prefers the page's project", () => {
    expect(captureProject(projects, 3, 2)).toBe(3);
  });

  it("falls back to the sidebar's last project when the page has none", () => {
    expect(captureProject(projects, 0, 3)).toBe(3);
  });

  it("skips a project the user can only read", () => {
    expect(captureProject(projects, 1, 4)).toBe(2);
  });

  it("is null when there is nowhere to create", () => {
    expect(captureProject([project(1, ProjectRole.Observer)], 1, 1)).toBeNull();
  });
});
