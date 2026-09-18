using System;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// One scope change on an active sprint (card added to / removed from it),
    /// with title/points snapshotted at the moment of the change.
    /// </summary>
    public class SprintScopeEventDto
    {
        public long Id { get; set; }
        public long SprintId { get; set; }
        public long CardId { get; set; }
        public string CardTitle { get; set; } = string.Empty;
        public int? StoryPoints { get; set; }

        /// <summary>
        /// True when the card entered the sprint; false when it left.
        /// </summary>
        public bool Added { get; set; }

        public DateTime OccurredAt { get; set; }
    }
}
