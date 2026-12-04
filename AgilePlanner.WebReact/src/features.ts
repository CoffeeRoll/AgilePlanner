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
  /** The dependency graph, and its shortcuts on the planning, sprint and epic pages and in the card editor. */
  dependencies: boolean;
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
  dependencies: true,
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
    dependencies: project.enableDependencies,
  };
}

/**
 * Copy for the project-type picker, as catalog keys (projects.json) that the dialog translates as
 * it renders. Types are starting templates for the feature flags.
 *
 * Lists CORE features only (Specs/CodeQualityReview.md B3). A plugin's feature, such as "Poker",
 * listed here would be promised to anyone creating a project, whether or not the plugin is
 * installed. A project type seeds core's flags; it cannot seed a plugin that may not be there.
 */
export const PROJECT_TYPE_INFO = [
  {
    type: ProjectType.Generic,
    title: "projects.types.generic.title",
    description: "projects.types.generic.description",
    features: "projects.types.generic.features",
  },
  {
    type: ProjectType.Scrum,
    title: "projects.types.scrum.title",
    description: "projects.types.scrum.description",
    features: "projects.types.scrum.features",
  },
  {
    type: ProjectType.Kanban,
    title: "projects.types.kanban.title",
    description: "projects.types.kanban.description",
    features: "projects.types.kanban.features",
  },
  {
    type: ProjectType.Waterfall,
    title: "projects.types.waterfall.title",
    description: "projects.types.waterfall.description",
    features: "projects.types.waterfall.features",
  },
  {
    type: ProjectType.IssueTracker,
    title: "projects.types.issueTracker.title",
    description: "projects.types.issueTracker.description",
    features: "projects.types.issueTracker.features",
  },
] as const;
