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

        /// <summary>
        /// What more than one card on the level is called ("Epics"), for headings and navigation.
        /// </summary>
        public string PluralName { get; set; } = string.Empty;

        /// <summary>
        /// The translation key a seeded level's plural is shown by until it is renamed; null
        /// otherwise.
        /// </summary>
        public string? PluralNameKey { get; set; }

        public int Rank { get; set; }
    }
}
