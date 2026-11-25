namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// One level of the card hierarchy. Rank 0 is work; a type on a level may hold cards of types
    /// on lower levels.
    /// </summary>
    public class HierarchyLevelDto
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// The translation key a seeded level is shown by until it is renamed; null otherwise.
        /// </summary>
        public string? NameKey { get; set; }

        public int Rank { get; set; }
    }
}
