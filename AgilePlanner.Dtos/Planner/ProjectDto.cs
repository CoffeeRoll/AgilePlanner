using System;
using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    public class ProjectDto
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }

        /// <summary>
        /// Short uppercase identifier used in card references like "AGP-42".
        /// </summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>
        /// Workflow style: 0=Kanban, 1=Scrum, 2=Waterfall, 3=IssueTracker, 4=Generic.
        /// A starting template - the feature flags below are the live configuration.
        /// </summary>
        public int Type { get; set; }

        public bool EnableSprints { get; set; }
        public bool EnableEpics { get; set; }
        public bool EnableStoryPoints { get; set; }
        public bool EnableReports { get; set; }

        /// <summary>
        /// When true, board drops into a column at its WIP limit are blocked.
        /// </summary>
        public bool EnforceWipLimits { get; set; }

        /// <summary>
        /// Timeline (Gantt) planning of epics and tasks by start/due dates.
        /// </summary>
        public bool EnableGantt { get; set; }

        /// <summary>
        /// Test plan documents (test procedures).
        /// </summary>
        public bool EnableTestPlans { get; set; }

        /// <summary>
        /// The dependency graph and its shortcuts.
        /// </summary>
        public bool EnableDependencies { get; set; }

        /// <summary>
        /// Type for newly created cards: 0=Task, 1=Bug, 2=Story, 3=Epic, 4=Feature.
        /// </summary>

        public long? ParentProjectId { get; set; }

        /// <summary>
        /// Name of the parent program (enriched), for "this project is parented" notices.
        /// </summary>
        public string? ParentProjectName { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public string CreatedByName { get; set; } = string.Empty;

        /// <summary>
        /// The requesting user's role: 0=Member, 1=Admin, 2=Observer, null=not a member
        /// (read-only viewer of a public project).
        /// </summary>
        public int? MyRole { get; set; }

        /// <summary>
        /// When true, any signed-in user can view the project read-only.
        /// </summary>
        public bool IsPublic { get; set; }

        /// <summary>
        /// True when the requesting user has starred this project (dashboard pinning).
        /// </summary>
        public bool IsFavorite { get; set; }

        /// <summary>
        /// Raw setting: true=archive deleted cards, false=delete permanently, null=inherit.
        /// </summary>
        public bool? ArchiveDeletedCards { get; set; }

        /// <summary>
        /// Setting resolved through the parent chain (default: archive).
        /// </summary>
        public bool EffectiveArchiveDeletedCards { get; set; } = true;

        /// <summary>
        /// Raw setting: true=ask before closing outside the board, false=never ask,
        /// null=inherit.
        /// </summary>
        public bool? ConfirmDirectClose { get; set; }

        /// <summary>
        /// Setting resolved through the parent chain (default: ask).
        /// </summary>
        public bool EffectiveConfirmDirectClose { get; set; } = true;

        /// <summary>
        /// Names of plugins turned off for this project (system-disabled plugins
        /// are off everywhere and are not listed here).
        /// </summary>
        public List<string> DisabledPlugins { get; set; } = new();
    }
}
