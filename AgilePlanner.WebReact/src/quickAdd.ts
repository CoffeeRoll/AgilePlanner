import { CardType, ProjectType, type CardTypeDefinitionDto, type CreateCardDto } from "./types";

/**
 * The three decisions the quick-add dialog makes, kept here as pure functions (Specs/QuickAdd.md).
 *
 * They are separated from the dialog because they are the part with rules in them: which types a
 * project may create, what a type change does to the destination, and which type is preselected.
 * The dialog around them is fields and a submit button.
 */

/** Where a new card lands. Prefilled from whichever "+" was pressed. */
export type Destination =
  /** No sprint, no column, no epic: the project's backlog. */
  | { kind: "backlog" }
  | { kind: "sprint"; sprintId: number; label: string }
  | { kind: "epic"; epicId: number; label: string }
  | {
      kind: "boardCell";
      /** The board the column belongs to; the combined view can borrow a sprint board's columns. */
      boardId: number;
      columnId: number;
      /** Set in configured-lane mode; null in assignee mode. */
      swimlaneId: number | null;
      /** Set in assignee-lane mode, so a card added to someone's lane arrives assigned. */
      assignedUserId: string | null;
      /** The board's current scope: the selected sprint, else the first active one, else none. */
      sprintId: number | null;
      label: string;
    }
  /**
   * Nowhere schedulable: the card exists in the project and is placed from the timeline.
   * Only markers land here.
   */
  | { kind: "project" };

export const BACKLOG: Destination = { kind: "backlog" };
export const PROJECT_ONLY: Destination = { kind: "project" };

/**
 * The types this project can actually create, in the order they should be offered.
 *
 * Mirrors the server's rules rather than restating them loosely, because anything offered here
 * and refused by `ValidateProgramRulesAsync` is a dead option the user has no way to understand:
 *
 * - a Program plans only Program Epics and Milestones, and a custom type in a program is
 *   rejected outright (it has no built-in type, so it is neither of the two allowed);
 * - a Program Epic outside a program is refused;
 * - a Subtask is created from inside its parent task, which is the only place a parent is known,
 *   so it is never offered here.
 */
export function offeredTypes(
  types: CardTypeDefinitionDto[],
  projectType: ProjectType,
): CardTypeDefinitionDto[] {
  if (projectType === ProjectType.Program) {
    return types.filter(
      (t) => t.isBuiltIn && (t.type === CardType.ProgramEpic || t.type === CardType.Milestone),
    );
  }
  return types.filter(
    (t) => !(t.isBuiltIn && (t.type === CardType.ProgramEpic || t.type === CardType.Subtask)),
  );
}

/** What a destination adjustment did, so the dialog can say why the field changed under them. */
export interface Adjusted {
  destination: Destination;
  /** Null when nothing moved. */
  note: string | null;
}

/**
 * The destination a type permits, given the one currently chosen.
 *
 * The alternative designs were to filter the type list by destination or the destination list by
 * type; both hide the option you wanted and explain nothing. Adjusting and saying so is the only
 * version where the rule is learnable. It also matches what the server does anyway: `AddAsync`
 * nulls a non-schedulable card's SprintId and `ValidateEpicAsync` nulls a container's EpicId,
 * rather than refusing the card, so this surfaces a decision that was already going to be made.
 */
export function adjustDestination(
  type: CardTypeDefinitionDto | undefined,
  destination: Destination,
): Adjusted {
  if (!type) {
    return { destination, note: null };
  }

  // A marker is not work: it has no column, no sprint and no parent, only dates.
  if (type.timelineMarker) {
    return destination.kind === "project"
      ? { destination, note: null }
      : {
          destination: PROJECT_ONLY,
          note: `${type.name}s live on the timeline, so this one is not placed in a bucket.`,
        };
  }

  // Containers are not scheduled. They hold the work that is.
  if (!type.schedulable && (destination.kind === "sprint" || destination.kind === "boardCell")) {
    return {
      destination: BACKLOG,
      note: `${type.name}s are not scheduled into a sprint, so this one goes to the backlog.`,
    };
  }

  // An epic cannot sit inside an epic; the server nulls the parent rather than refusing.
  if (type.canContainChildren && !type.schedulable && destination.kind === "epic") {
    return {
      destination: BACKLOG,
      note: `${type.name}s are not nested inside an epic, so this one goes to the backlog.`,
    };
  }

  // A schedulable type is welcome anywhere, including "project" - but "project" only exists
  // because a marker put it there, so send real work back to the backlog.
  if (destination.kind === "project" && type.schedulable) {
    return { destination: BACKLOG, note: null };
  }

  return { destination, note: null };
}

/**
 * The type to select when the dialog opens.
 *
 * `stored` is what this user last created in this project, which is the whole replacement for the
 * per-project default setting: it is self-tuning, per person, and needs no decision from anyone.
 * It is a convenience rather than data, so anything unusable about it falls through quietly - a
 * type that was deleted, a project whose types are all custom, or a first visit with nothing
 * stored at all.
 */
export function preselectedType(
  stored: number | null,
  offered: CardTypeDefinitionDto[],
): CardType | null {
  if (offered.length === 0) {
    return null;
  }
  if (stored !== null && offered.some((t) => t.type === stored)) {
    return stored;
  }

  // The lowest-level schedulable type: ordinary work rather than a container or a marker. Derived
  // from capabilities rather than named, so a project that has replaced the built-ins with its own
  // types still gets a sensible answer.
  const schedulable = offered.filter((t) => t.schedulable);
  if (schedulable.length > 0) {
    return schedulable.reduce((lowest, t) =>
      (t.level ?? Number.MAX_SAFE_INTEGER) < (lowest.level ?? Number.MAX_SAFE_INTEGER) ? t : lowest,
    ).type;
  }
  return offered[0].type;
}

/** The create payload for a title, a type and a destination. */
export function buildCreate(
  projectId: number,
  title: string,
  type: CardType,
  destination: Destination,
  description?: string,
): CreateCardDto {
  const body: CreateCardDto = { projectId, title: title.trim(), type };
  if (description && description.trim()) {
    body.description = description.trim();
  }
  switch (destination.kind) {
    case "sprint":
      body.sprintId = destination.sprintId;
      break;
    case "epic":
      body.epicId = destination.epicId;
      break;
    case "boardCell":
      body.boardId = destination.boardId;
      body.columnId = destination.columnId;
      body.swimlaneId = destination.swimlaneId;
      body.assignedUserId = destination.assignedUserId;
      body.sprintId = destination.sprintId;
      break;
    case "backlog":
    case "project":
      break;
  }
  return body;
}
