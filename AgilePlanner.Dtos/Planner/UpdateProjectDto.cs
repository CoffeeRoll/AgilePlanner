using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    public class UpdateProjectDto
    {
        public required string Name { get; set; }

        public string? Description { get; set; }

        /// <summary>Workflow style: 0=Kanban, 1=Scrum, 2=Waterfall, 3=IssueTracker, 4=Generic.</summary>
        public int Type { get; set; }

        public long? ParentProjectId { get; set; }

        /// <summary>true=archive deleted cards, false=delete permanently, null=inherit from parent.</summary>
        public bool? ArchiveDeletedCards { get; set; }

        /// <summary>Ask before closing a work item outside the board; null inherits.</summary>
        public bool? ConfirmDirectClose { get; set; }

        /// <summary>true=any signed-in user can view read-only, false=members only, null=unchanged.</summary>
        public bool? IsPublic { get; set; }

        // Feature toggles; null leaves the current value unchanged.
        public bool? EnableSprints { get; set; }
        public bool? EnableEpics { get; set; }
        public bool? EnableStoryPoints { get; set; }
        public bool? EnableReports { get; set; }
        public bool? EnforceWipLimits { get; set; }
        public bool? EnableGantt { get; set; }
        public bool? EnableTestPlans { get; set; }

        /// <summary>Type for newly created cards; null leaves it unchanged.</summary>
        public int? DefaultCardType { get; set; }

        /// <summary>Plugin names to turn off for this project; null leaves it unchanged.</summary>
        public List<string>? DisabledPlugins { get; set; }
    }
}
