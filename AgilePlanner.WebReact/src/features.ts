import { CardType, ProjectType } from "./types";

/**
 * Feature set derived from a project's type. This is what makes the five project types
 * genuinely different: each type enables the workflows that fit it. Generic keeps
 * everything available (all optional). UI-level gating; the API allows all operations.
 */
export interface ProjectFeatures {
  /** Sprint planning, activation, completion, archive. */
  sprints: boolean;
  /** Epic breakdown. */
  epics: boolean;
  /** Story-point estimation (and the points field on cards). */
  storyPoints: boolean;
  /** Planning poker (requires storyPoints). */
  poker: boolean;
  /** Sprint-based reports (burndown/velocity — requires sprints). */
  reports: boolean;
  /** Enforce WIP limits on the board: drops over the limit are blocked, not just flagged. */
  hardWip: boolean;
  /** Default type for newly created cards. */
  defaultCardType: CardType;
}

export function projectFeatures(type: ProjectType): ProjectFeatures {
  switch (type) {
    case ProjectType.Kanban:
      // Continuous flow: no iterations, the board IS the plan; WIP limits are enforced.
      return { sprints: false, epics: true, storyPoints: true, poker: true, reports: false, hardWip: true, defaultCardType: CardType.Task };
    case ProjectType.Scrum:
      // Full iteration workflow.
      return { sprints: true, epics: true, storyPoints: true, poker: true, reports: true, hardWip: false, defaultCardType: CardType.Task };
    case ProjectType.Waterfall:
      // Sequential phases; deliverables map to epics, no iteration mechanics.
      return { sprints: false, epics: true, storyPoints: false, poker: false, reports: false, hardWip: false, defaultCardType: CardType.Task };
    case ProjectType.IssueTracker:
      // Ticket flow: priority-driven, no planning ceremony.
      return { sprints: false, epics: false, storyPoints: false, poker: false, reports: false, hardWip: false, defaultCardType: CardType.Bug };
    default:
      // Generic: everything available, nothing enforced.
      return { sprints: true, epics: true, storyPoints: true, poker: true, reports: true, hardWip: false, defaultCardType: CardType.Task };
  }
}

/** Copy for the project-type picker. */
export const PROJECT_TYPE_INFO: { type: ProjectType; title: string; description: string; features: string }[] = [
  {
    type: ProjectType.Generic,
    title: "Generic",
    description: "A flexible workspace with every feature available and nothing enforced. Good default when you're not sure.",
    features: "Board · Backlog · Sprints · Epics · Points · Poker · Reports",
  },
  {
    type: ProjectType.Scrum,
    title: "Scrum",
    description: "Time-boxed sprints: plan the backlog into iterations, track the active sprint on the board, review burndown and velocity.",
    features: "Board · Backlog · Sprints · Epics · Points · Poker · Reports",
  },
  {
    type: ProjectType.Kanban,
    title: "Kanban",
    description: "Continuous flow without iterations. The board is the plan, and WIP limits are enforced — drops over the limit are blocked.",
    features: "Board · Backlog · Epics · Points · Poker · Enforced WIP limits",
  },
  {
    type: ProjectType.Waterfall,
    title: "Waterfall",
    description: "Sequential phases (requirements → design → implementation → verification). Deliverables are organized as epics.",
    features: "Phase board · Backlog · Epics",
  },
  {
    type: ProjectType.IssueTracker,
    title: "Issue tracker",
    description: "Lightweight ticket flow: open → in progress → resolved → closed. New items default to Bug and priority drives ordering.",
    features: "Ticket board · Backlog · Priorities",
  },
];
