namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// A new level of the card hierarchy, or a new name for one. Levels are added anywhere above
    /// work and renamed, but never reordered (Specs/CardHierarchy.md, "Levels").
    /// </summary>
    public class UpsertHierarchyLevelDto
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// On create: where the level goes. The level at this rank and those above it move up one
        /// to make room, keeping their order. 1 or more; work is rank 0 and stays there. Ignored on
        /// a rename.
        /// </summary>
        public int? Rank { get; set; }
    }
}
