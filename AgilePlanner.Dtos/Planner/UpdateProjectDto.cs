using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    public class UpdateProjectDto
    {
        public required string Name { get; set; }

        public string? Description { get; set; }

        /// <summary>
        /// Short project key ("AGP"); null or blank leaves it unchanged.
        /// </summary>
        /// <remarks>
        /// Changing it changes how every task in the project is REFERENCED - AGP-42 becomes NEW-42
        /// - because a ref is the key and the card's number rendered together rather than anything
        /// stored. Old refs written down elsewhere stop resolving, which is why the UI says so
        /// before saving.
        /// </remarks>
        public string? Key { get; set; }

        /// <summary>
        /// Workflow style: 0=Kanban, 1=Scrum, 2=Waterfall, 3=IssueTracker, 4=Generic.
        /// </summary>
        public int Type { get; set; }

        public long? ParentProjectId { get; set; }

        /// <summary>
        /// true=archive deleted cards, false=delete permanently, null=inherit from parent.
        /// </summary>
        public bool? ArchiveDeletedCards { get; set; }

        /// <summary>
        /// Ask before closing a work item outside the board; null inherits.
        /// </summary>
        public bool? ConfirmDirectClose { get; set; }

        /// <summary>
        /// true=any signed-in user can view read-only, false=members only, null=unchanged.
        /// </summary>
        public bool? IsPublic { get; set; }

        // Feature toggles; null leaves the current value unchanged.
        public bool? EnableSprints { get; set; }
        public bool? EnableEpics { get; set; }
        public bool? EnableStoryPoints { get; set; }
        public bool? EnableReports { get; set; }
        public bool? EnforceWipLimits { get; set; }
        public bool? EnableGantt { get; set; }
        public bool? EnableTestPlans { get; set; }
        public bool? EnableDependencies { get; set; }

        /// <summary>
        /// Type for newly created cards; null leaves it unchanged.
        /// </summary>

        /// <summary>
        /// Plugin names to turn off for this project; null leaves it unchanged.
        /// </summary>
        public List<string>? DisabledPlugins { get; set; }
    }
}
