import { ProjectType, type ProjectDto } from "./types";

/**
 * A project's enabled feature set. The project TYPE is only a starting template - it seeds
 * these flags server-side at creation; admins can toggle each feature afterwards in project
 * settings. UI-level gating; the API allows all operations.
 */
export interface ProjectFeatures {
  /** Sprint planning, activation, completion, archive. */
  sprints: boolean;
  /** Epic breakdown. */
  epics: boolean;
  /** Story-point estimation (and the points field on cards). */
  storyPoints: boolean;
  /** Sprint-based reports (burndown/velocity - requires sprints). */
  reports: boolean;
  /** Enforce WIP limits on the board: drops over the limit are blocked, not just flagged. */
  hardWip: boolean;
  /** Timeline (Gantt) planning of epics and tasks by start/due dates. */
  gantt: boolean;
  /** Test plan documents (test procedures). */
  testPlans: boolean;
}

/** Used before the project loads: everything available, nothing enforced. */
const ALL_ENABLED: ProjectFeatures = {
  sprints: true,
  epics: true,
  storyPoints: true,
  reports: true,
  hardWip: false,
  gantt: true,
  testPlans: true,
};

export function projectFeatures(project?: ProjectDto | null): ProjectFeatures {
  if (!project) return ALL_ENABLED;
  return {
    sprints: project.enableSprints,
    epics: project.enableEpics,
    storyPoints: project.enableStoryPoints,
    reports: project.enableReports,
    hardWip: project.enforceWipLimits,
    gantt: project.enableGantt,
    testPlans: project.enableTestPlans,
  };
}

/**
 * Copy for the project-type picker. Types are starting templates for the feature flags.
 *
 * Lists CORE features only. It used to advertise "Poker" on three of the five types, which the
 * create-project dialog then promised to anyone creating a project - whether or not the planning
 * poker plugin was installed (Specs/CodeQualityReview.md B3). A project type seeds core's flags;
 * it cannot seed a plugin that may not be there.
 */
export const PROJECT_TYPE_INFO: { type: ProjectType; title: string; description: string; features: string }[] = [
  {
    type: ProjectType.Generic,
    title: "Generic",
    description: "A flexible workspace with every feature available and nothing enforced. Good default when you're not sure.",
    features: "Board | Backlog | Sprints | Epics | Points | Reports",
  },
  {
    type: ProjectType.Scrum,
    title: "Scrum",
    description: "Time-boxed sprints: plan the backlog into iterations, track the active sprint on the board, review burndown and velocity.",
    features: "Board | Backlog | Sprints | Epics | Points | Reports",
  },
  {
    type: ProjectType.Kanban,
    title: "Kanban",
    description: "Continuous flow without iterations. The board is the plan, and WIP limits are enforced - drops over the limit are blocked.",
    features: "Board | Backlog | Epics | Points | Enforced WIP limits",
  },
  {
    type: ProjectType.Waterfall,
    title: "Waterfall",
    description: "Sequential phases (requirements -> design -> implementation -> verification). Deliverables are organized as epics and planned on a timeline.",
    features: "Phase board | Backlog | Epics | Timeline (Gantt)",
  },
  {
    type: ProjectType.IssueTracker,
    title: "Issue tracker",
    description: "Lightweight ticket flow: open -> in progress -> resolved -> closed. Priority drives ordering.",
    features: "Ticket board | Backlog | Priorities",
  },
];
