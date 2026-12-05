using System;
using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// The cards in a scope, the links among them and to them, and what the plan gets wrong about
    /// those links (GET projects/{id}/dependencies).
    /// </summary>
    public class DependencyGraphDto
    {
        public DependencyScopeDto Scope { get; set; } = new();

        /// <summary>
        /// Every card on the graph (in scope with links, and the other ends of those links) and
        /// every card in the side list (in scope, no links).
        /// </summary>
        public List<DependencyCardDto> Cards { get; set; } = [];

        /// <summary>
        /// Every link the caller can see that touches a card in scope.
        /// </summary>
        public List<CardLinkDto> Links { get; set; } = [];

        /// <summary>
        /// Every sprint a returned card is planned in, and every active or planned sprint of the
        /// graph's project, even an empty one.
        /// </summary>
        public List<DependencySprintDto> Sprints { get; set; } = [];

        public List<DependencyProblemDto> Problems { get; set; } = [];

        /// <summary>
        /// Cards in scope with links, before the limit.
        /// </summary>
        public int LinkedTotal { get; set; }

        /// <summary>
        /// Cards in scope without links, before the limit.
        /// </summary>
        public int ListedTotal { get; set; }

        /// <summary>
        /// True when a limit left cards out. The graph keeps the cards with the most links.
        /// </summary>
        public bool Truncated { get; set; }

        /// <summary>
        /// For a sprint scope: the most open cards in one line of order links inside the sprint.
        /// </summary>
        public int? LongestChain { get; set; }
    }

    /// <summary>
    /// What a dependency graph was asked for.
    /// </summary>
    public class DependencyScopeDto
    {
        /// <summary>
        /// "card", "sprint", "container", "backlog" or "all" (the backlog and every open sprint).
        /// </summary>
        public string Kind { get; set; } = string.Empty;

        /// <summary>
        /// The card, sprint or container id; null for the backlog and for all.
        /// </summary>
        public long? Id { get; set; }

        /// <summary>
        /// The sprint's name or the card's title; empty for the backlog and for all.
        /// </summary>
        public string Title { get; set; } = string.Empty;

        /// <summary>
        /// For a card scope, how many links out it reaches.
        /// </summary>
        public int? Depth { get; set; }
    }

    /// <summary>
    /// One card on a dependency graph: what a node shows and what the checks need.
    /// </summary>
    public class DependencyCardDto
    {
        public long Id { get; set; }
        public long ProjectId { get; set; }

        /// <summary>
        /// Project key and number, e.g. "CHK-12".
        /// </summary>
        public string Ref { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;
        public long CardTypeId { get; set; }
        public string TypeName { get; set; } = string.Empty;
        public string? TypeNameKey { get; set; }
        public string TypeColor { get; set; } = string.Empty;

        /// <summary>
        /// The type's level rank: 0 for work, higher for containers.
        /// </summary>
        public int? LevelRank { get; set; }

        public bool IsDone { get; set; }
        public long? SprintId { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? DueDate { get; set; }
        public long? ParentId { get; set; }
        public string? ParentTitle { get; set; }
        public Guid? AssignedUserId { get; set; }
        public string? AssignedUserName { get; set; }
        public int? StoryPoints { get; set; }

        /// <summary>
        /// False for a card outside the scope that a card in scope is linked to.
        /// </summary>
        public bool InScope { get; set; }

        /// <summary>
        /// True for a card in scope with no links the caller can see: it belongs in the side list.
        /// </summary>
        public bool Listed { get; set; }

        /// <summary>
        /// Links this card has that the response leaves out: past the edge of a card scope, or
        /// past a limit.
        /// </summary>
        public int HiddenLinks { get; set; }
    }

    /// <summary>
    /// A sprint a card on the graph is planned in.
    /// </summary>
    public class DependencySprintDto
    {
        public long Id { get; set; }
        public long ProjectId { get; set; }
        public string ProjectKey { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }

        /// <summary>
        /// 0 planned, 1 active, 2 completed.
        /// </summary>
        public int Status { get; set; }

        /// <summary>
        /// Its place in its project's sprint order: completed, then active, then planned, each by
        /// start date with undated ones last, then by creation.
        /// </summary>
        public int Ordinal { get; set; }
    }

    /// <summary>
    /// One thing the plan gets wrong about the links: a prerequisite planned later than the card
    /// that waits on it, one not planned at all, two cards planned together, or a loop.
    /// </summary>
    public class DependencyProblemDto
    {
        /// <summary>
        /// "outOfOrder", "notPlanned", "loop", "sameSprint" or "overlaps".
        /// </summary>
        public string Kind { get; set; } = string.Empty;

        /// <summary>
        /// "error" or "warning".
        /// </summary>
        public string Severity { get; set; } = string.Empty;

        /// <summary>
        /// The link, or every link of a loop.
        /// </summary>
        public List<long> LinkIds { get; set; } = [];

        /// <summary>
        /// The prerequisite first, then the card that waits on it; a loop's cards in order.
        /// </summary>
        public List<long> CardIds { get; set; } = [];
    }

    /// <summary>
    /// How many problems touch one of a project's open sprints, for its header on the planning page.
    /// </summary>
    public class DependencyProblemCountDto
    {
        public long SprintId { get; set; }
        public int Errors { get; set; }
        public int Warnings { get; set; }
    }
}
