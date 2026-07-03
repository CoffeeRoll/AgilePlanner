using System;

namespace AgilePlanner.Dtos.Planner
{
    public class ProjectDto
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }

        /// <summary>Short uppercase identifier used in card references like "AGP-42".</summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>Workflow style: 0=Kanban, 1=Scrum, 2=Waterfall, 3=IssueTracker, 4=Generic.</summary>
        public int Type { get; set; }

        public long? ParentProjectId { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public string CreatedByName { get; set; } = string.Empty;

        /// <summary>The requesting user's role on this project: 0=Member, 1=Admin, null=no access.</summary>
        public int? MyRole { get; set; }

        /// <summary>Raw setting: true=archive deleted cards, false=delete permanently, null=inherit.</summary>
        public bool? ArchiveDeletedCards { get; set; }

        /// <summary>Setting resolved through the parent chain (default: archive).</summary>
        public bool EffectiveArchiveDeletedCards { get; set; } = true;
    }
}
