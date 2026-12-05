/**
 * Work items, their types, links and comments. The largest group, because a card is what the app is mostly about.
 *
 * Split out of a single 1,094-line `types.ts` (Specs/CodeQualityReview.md D4). `types.ts` still
 * re-exports every name, so this is a change to where things live and not to how they are imported.
 */

export enum CardType {
  Task = 0,
  Bug = 1,
  Story = 2,
  Epic = 3,
  Feature = 4,
  /** Program-level epic (Program projects only). */
  ProgramEpic = 5,
  /** Single-date marker on the program timeline (Program projects only). */
  Milestone = 6,
  /** A child item decomposing a Task (via CardDto.parentId); not schedulable on its own. */
  Subtask = 7,
}

/**
 * A card type and what it does (from GET projects/{id}/card-types): the built-ins and the project's
 * custom types. Behavior should be gated by these rather than by checking a specific `CardType`
 * (see Specs/CardHierarchy.md).
 */
export interface CardTypeDefinitionDto {
  /** Matches CardDto.type. */
  type: CardType;
  name: string;
  /** The translation key a seeded type is shown by until renamed; null otherwise. */
  nameKey?: string | null;
  /** Chip color (hex). */
  color: string;
  /** "WorkItem" | "Container" | "Marker". */
  kind: "WorkItem" | "Container" | "Marker";
  isBuiltIn: boolean;
  schedulable: boolean;
  timelineMarker: boolean;
  canContainChildren: boolean;
  rollUpCompletion: boolean;
  /** The rank of the level it sits on: 0 for work, higher for containers. Null for a marker. */
  level: number | null;
  /** A card of this type cannot close while any line of its checklist is open. */
  checklistBlocksClose: boolean;
  /** The level it sits on, and its name. Null for a marker. */
  levelId?: number | null;
  levelName?: string | null;
  levelNameKey?: string | null;
  /** Where a card of the type can be created. */
  scope: "Project" | "Program" | "Both";
  /** A container that can be planned into a sprint, committing the work under it. */
  plannable: boolean;
  /** Its children's dates default from its own and must fall inside them. */
  childrenWithinDates: boolean;
  /** The types it may hold; empty for any type on a lower level. */
  allowedChildTypeIds: number[];
  /** Cannot be chosen for a new card; cards that have it keep it. */
  isRetired: boolean;
  /** Hidden from this project's pickers, by it or a project above it. */
  isHidden?: boolean;
  /** Hidden by this project itself, so it can show it again here. */
  hiddenHere?: boolean;
  /** The project that defined a custom type; null for a built-in. */
  projectId?: number | null;
}

/** One level of the card hierarchy (GET card-levels). Rank 0 is work. */
export interface HierarchyLevelDto {
  id: number;
  name: string;
  /** The translation key a seeded level is shown by until renamed; null otherwise. */
  nameKey?: string | null;
  /** What more than one card on the level is called ("Epics"), for headings and navigation. */
  pluralName: string;
  /** The translation key a seeded level's plural is shown by until renamed; null otherwise. */
  pluralNameKey?: string | null;
  rank: number;
}

/** Create/edit payload for a project's custom card type (project admins). On create the base
 * `kind` presets capabilities; on edit only name and color change. */
export interface UpsertCardTypeDto {
  name: string;
  /** Chip color as a hex string (e.g. "#5C6BC0"). */
  color?: string | null;
  /** "WorkItem" | "Container" | "Marker" - used on create to preset capabilities. */
  kind?: "WorkItem" | "Container" | "Marker" | null;
  /** The level it sits on; on create, null for the one its kind implies. */
  levelId?: number | null;
  /** Whether a card of the type must have its checklist done before it closes. */
  checklistBlocksClose?: boolean | null;
  scope?: "Project" | "Program" | "Both" | null;
  plannable?: boolean | null;
  rollUpCompletion?: boolean | null;
  childrenWithinDates?: boolean | null;
  /** The types a container may hold; empty for any lower level. */
  allowedChildTypeIds?: number[] | null;
  isRetired?: boolean | null;
}

export interface CardDto {
  id: number;
  projectId: number;
  boardId?: number | null;
  columnId?: number | null;
  swimlaneId?: number | null;
  sprintId?: number | null;
  number: number;
  projectKey: string;
  /** The parent when it is in the same project (an older name for parentId; says nothing of its type). */
  epicId?: number | null;
  epicTitle?: string | null;
  epicColor?: string | null;
  /** The container the card sits in, in its project or the program above. */
  parentId?: number | null;
  parentTitle?: string | null;
  /** The parent when it is in the program above (an older name for parentId). */
  programEpicId?: number | null;
  programEpicTitle?: string | null;
  color?: string | null;
  /** Free-form labels (normalized server-side). */
  tags: string[];
  title: string;
  description?: string | null;
  /** The card's type id - a built-in `CardType` value or a custom type's row id. Render the chip
   * from `typeName`/`typeColor`; only compare to `CardType` members for built-in-specific UI. */
  type: CardType;
  /** The type's display name (enriched) - "Task", "Spike", ... */
  typeName: string;
  /** The translation key a seeded type is shown by until renamed (enriched); show `typeName` when null. */
  typeNameKey?: string | null;
  /** The type's chip color as a hex string (enriched). */
  typeColor: string;
  /** Type capabilities (enriched server-side). Gate behavior on these, not on `type`, so custom
   * types behave correctly. See Specs/CardTypes.md. */
  schedulable: boolean;
  timelineMarker: boolean;
  canContainChildren: boolean;
  /** The rank of the level the card's type sits on: 0 for work, higher for a container. Null for a marker. */
  levelRank?: number | null;
  levelName?: string | null;
  /** A container that can be planned into a sprint. */
  plannable: boolean;
  /** Workflow state name. Cards start in "New"; "Closed" means complete. */
  state: string;
  priority?: number | null;
  sortOrder?: number | null;
  storyPoints?: number | null;
  /** Different after every write to the card. An editor sends back the one it loaded, so that
   * its save is refused when the card has changed since. It does not count. */
  version: number;
  /** Optional time tracking, in minutes. */
  allocatedMinutes?: number | null;
  spentMinutes?: number | null;
  completedAt?: string | null;
  /** Optional planned start/due dates (timeline planning). */
  startDate?: string | null;
  dueDate?: string | null;
  /** Attention flag and blocked status (set via the board's context menu). */
  isFlagged: boolean;
  isBlocked: boolean;
  blockedReason?: string | null;
  assignedUserId?: string | null;
  assignedUserName?: string | null;
  assignedUserImageUrl?: string | null;
  commentCount: number;
  /** How much of the card's checklist is done, out of how many items. Both 0 with no checklist. */
  checklistDone: number;
  checklistTotal: number;
  /** For a CONTAINER card (epic or custom container): how much work sits inside it. Enriched by
   * the epics endpoint only - 0 everywhere else. Direct members only, so a subtask counts toward
   * its parent rather than its parent's epic. See Specs/EpicsPage.md. */
  itemCount: number;
  doneItemCount: number;
  totalPoints: number;
  donePoints: number;
  /** Who deleted this and when, from the audit trail. Enriched by the archive endpoint only;
   * null for rows deleted before the trail existed - show "deleted" without a name. */
  deletedByName?: string | null;
  deletedAt?: string | null;
  createdAt: string;
  updatedAt: string;
  createdByName: string;
  /** Plugin state as raw JSON keyed by plugin key (contributed field values, hook data). */
  pluginState?: string | null;
}

export interface CardLinkDto {
  id: number;
  linkTypeId: number;
  sourceCardId: number;
  sourceRef: string;
  sourceTitle: string;
  targetCardId: number;
  targetRef: string;
  targetTitle: string;
}

export interface CreateCardLinkDto {
  sourceCardId: number;
  targetCardId: number;
  linkTypeId: number;
}

/** A change to a link in place: its type, its direction, or both. */
export interface UpdateCardLinkDto {
  linkTypeId: number;
  /** True swaps the source and the target. */
  reverse: boolean;
}

export interface LinkTypeDto {
  id: number;
  forwardLabel: string;
  reverseLabel: string;
  isBuiltIn: boolean;
  /** Whether a link of this type means its source finishes before its target can start. */
  setsOrder: boolean;
}

export interface CreateLinkTypeDto {
  forwardLabel: string;
  reverseLabel: string;
  setsOrder?: boolean;
}

export interface UpdateLinkTypeDto {
  setsOrder: boolean;
}

/** The Epics browse response: container cards plus the work belonging to none of them. */
export interface EpicsResultDto {
  epics: CardDto[];
  unassignedItemCount: number;
  unassignedDoneItemCount: number;
  unassignedTotalPoints: number;
  unassignedDonePoints: number;
  /** For each container level, the work in no container on it: its "No {level}" bucket. */
  outsideLevels?: OutsideLevelDto[];
}

/** The work in no container on one level. A story straight in an epic is in no feature. */
export interface OutsideLevelDto {
  levelId: number;
  itemCount: number;
  doneItemCount: number;
  totalPoints: number;
  donePoints: number;
}

/** One piece of work in a container's plan. */
export interface PlanItemDto {
  id: number;
  number: number;
  /** "AGP-42". */
  ref: string;
  title: string;
  storyPoints?: number | null;
  sprintId?: number | null;
  /** The sprint it is in now; null in the backlog. */
  sprintName?: string | null;
}

/** What planning a container into a sprint (or the backlog) would do, or did. */
export interface PlanPreviewDto {
  containerId: number;
  sprintId?: number | null;
  /** Open work from the backlog or a sprint not started, which moves. */
  moving: PlanItemDto[];
  /** Open work in the running sprint, which stays. */
  inRunningSprint: PlanItemDto[];
  /** Closed work, which stays where it was done. */
  closed: number;
  /** Open work already there. */
  alreadyThere: number;
}

/** One line of a card's checklist. */
export interface ChecklistItemDto {
  id: number;
  cardId: number;
  title: string;
  isDone: boolean;
  /** Order within the checklist, 0-based. */
  position: number;
  /** When it was ticked off; null while open. */
  completedAt?: string | null;
}

export interface CardCommentDto {
  id: number;
  cardId: number;
  body: string;
  authorName: string;
  createdAt: string;
}

export interface CreateCardDto {
  projectId: number;
  boardId?: number | null;
  columnId?: number | null;
  swimlaneId?: number | null;
  sprintId?: number | null;
  epicId?: number | null;
  /** The container the card sits in, in its project or the program above. */
  parentId?: number | null;
  /** Parent Program Epic (required for epics in a project under a program). */
  programEpicId?: number | null;
  color?: string | null;
  /** Free-form labels (normalized server-side). */
  tags?: string[] | null;
  title: string;
  description?: string | null;
  type: CardType;
  priority?: number | null;
  storyPoints?: number | null;
  assignedUserId?: string | null;
  /** Optional planned start/due dates (program items created on the timeline). */
  startDate?: string | null;
  dueDate?: string | null;
}

export interface UpdateCardDto {
  boardId?: number | null;
  columnId?: number | null;
  swimlaneId?: number | null;
  sprintId?: number | null;
  /** The card's parent: the container it sits in, in its project or the program above. */
  parentId?: number | null;
  /** Older name for the parent, read by the server only when parentId is absent. */
  epicId?: number | null;
  /** Older name for a parent in the program above, read only when parentId and epicId are absent. */
  programEpicId?: number | null;
  color?: string | null;
  /** Free-form labels. Full-replace; null or omitted clears them. */
  tags?: string[] | null;
  title: string;
  description?: string | null;
  type: CardType;
  /** Workflow state name; null/omitted leaves it unchanged. */
  state?: string | null;
  priority?: number | null;
  sortOrder?: number | null;
  storyPoints?: number | null;
  /** The version the caller loaded. When given, a save over a card written since is refused
   * with a 409. Null or omitted saves regardless. */
  version?: number | null;
  /** Optional time tracking, in minutes. Full-replace (null clears). */
  allocatedMinutes?: number | null;
  spentMinutes?: number | null;
  /** Planned start/due dates - full-replace like most fields here; round-trip current values. */
  startDate?: string | null;
  dueDate?: string | null;
  assignedUserId?: string | null;
  /** Plugin-contributed field values: contributor key -> field key -> value. Omitted leaves
   * plugin state unchanged; empty values clear the stored field. */
  pluginFields?: Record<string, Record<string, string | null>> | null;
}

/** One page of advanced-search results (GET cards/query). */
export interface QueryCardsResultDto {
  /** Total matches before paging. */
  total: number;
  items: CardDto[];
}

/** One plugin's contributed card fields (rendered generically by the card editor). */
export interface CardFieldContributorDto {
  provider: string;
  providerName: string;
  /** The contributing plugin's package id, which names the namespace its labels' translations are in. */
  package: string;
  fields: CardFieldDefinitionDto[];
}

export interface CardFieldDefinitionDto {
  key: string;
  label: string;
  /** "text" | "number" | "date" | "select" */
  type: string;
  options?: string[] | null;
  placeholder?: string | null;
}

/** Context-menu markers: each field applies only when non-null. */
export interface FlagCardDto {
  isFlagged?: boolean | null;
  isBlocked?: boolean | null;
  /** Optional note applied when isBlocked is set to true. */
  blockedReason?: string | null;
}

/** Timeline drag: sets only the planned start/due dates (null clears). */
export interface ScheduleCardDto {
  startDate?: string | null;
  dueDate?: string | null;
}

/** Reorder within the project ordering: set exactly one of the two (before wins). */
export interface ReorderCardDto {
  beforeCardId?: number | null;
  afterCardId?: number | null;
}

export interface MoveCardDto {
  columnId?: number | null;
  swimlaneId?: number | null;
  /** Position within the target cell; null keeps the card's current sort order. */
  targetIndex?: number | null;
}

export interface CreateCommentDto {
  cardId: number;
  body: string;
}
