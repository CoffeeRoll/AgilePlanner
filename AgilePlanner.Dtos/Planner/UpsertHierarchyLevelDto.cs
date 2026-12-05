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
        /// What more than one card on the level is called. On create, null means the name. On a
        /// rename, null keeps the plural unless the name changes, when the plural becomes the new
        /// name, so a renamed level is never headed by its old plural.
        /// </summary>
        public string? PluralName { get; set; }

        /// <summary>
        /// On create: where the level goes. The level at this rank and those above it move up one
        /// to make room, keeping their order. 1 or more; work is rank 0 and stays there. Ignored on
        /// a rename.
        /// </summary>
        public int? Rank { get; set; }
    }
}
