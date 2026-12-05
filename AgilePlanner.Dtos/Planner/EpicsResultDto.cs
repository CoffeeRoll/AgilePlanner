using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// The Epics browse response: the project's container cards, plus the work that belongs to none
    /// of them.
    /// </summary>
    /// <remarks>
    /// The "no epic" figures ship alongside the epics rather than being derived by the client,
    /// because they come from the same grouped query - so the bucket and the rows cannot disagree
    /// about the project's totals, and the client never has to download every card to work out what
    /// is left over.
    /// </remarks>
    public class EpicsResultDto
    {
        /// <summary>
        /// Container cards, each with ItemCount / TotalPoints / DonePoints filled in.
        /// </summary>
        public List<CardDto> Epics { get; set; } = new();

        /// <summary>
        /// Work items assigned to no container at all - the bucket where things go missing.
        /// Counts only; the detail page fetches the items themselves.
        /// </summary>
        public int UnassignedItemCount { get; set; }
        public int UnassignedDoneItemCount { get; set; }
        public int UnassignedTotalPoints { get; set; }
        public int UnassignedDonePoints { get; set; }

        /// <summary>
        /// For each container level, the work in no container on it. Counts only; the level's
        /// "No {level}" page fetches the items themselves.
        /// </summary>
        public List<OutsideLevelDto> OutsideLevels { get; set; } = new();
    }
}
