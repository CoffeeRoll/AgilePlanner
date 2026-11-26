using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// Where to plan a container's work: a sprint, or null for the backlog.
    /// </summary>
    public class PlanContainerDto
    {
        public long? SprintId { get; set; }
    }

    /// <summary>
    /// What planning a container would do, or did: the work under it that moves, and the work that
    /// stays and why (Specs/CardHierarchy.md, "Planning a container").
    /// </summary>
    public class PlanPreviewDto
    {
        public long ContainerId { get; set; }

        /// <summary>
        /// The sprint planned into, or null for the backlog.
        /// </summary>
        public long? SprintId { get; set; }

        /// <summary>
        /// Open work from the backlog or a sprint that has not started, which moves.
        /// </summary>
        public List<PlanItemDto> Moving { get; set; } = new();

        /// <summary>
        /// Open work in the running sprint, which stays: taking it out is a scope change that
        /// should be made on the card itself.
        /// </summary>
        public List<PlanItemDto> InRunningSprint { get; set; } = new();

        /// <summary>
        /// Closed work, which stays where it was done.
        /// </summary>
        public int Closed { get; set; }

        /// <summary>
        /// Open work already where it is being planned.
        /// </summary>
        public int AlreadyThere { get; set; }
    }

    /// <summary>
    /// One piece of work in a plan.
    /// </summary>
    public class PlanItemDto
    {
        public long Id { get; set; }
        public int Number { get; set; }

        /// <summary>
        /// "AGP-42" (enriched).
        /// </summary>
        public string Ref { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;
        public int? StoryPoints { get; set; }
        public long? SprintId { get; set; }

        /// <summary>
        /// The sprint it is in now, by name (enriched); null in the backlog.
        /// </summary>
        public string? SprintName { get; set; }
    }
}
