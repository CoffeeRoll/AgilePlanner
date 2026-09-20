namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// Create/edit payload for a project's custom card type. On create, the base
    /// <see cref="Kind"/> presets the type's capabilities (D4); on edit only the name and color
    /// change (the kind is fixed once cards may already be of the type).
    /// </summary>
    public class UpsertCardTypeDto
    {
        public required string Name { get; set; }

        /// <summary>
        /// Chip color as a hex string (e.g. "#5C6BC0").
        /// </summary>
        public string? Color { get; set; }

        /// <summary>
        /// "WorkItem" | "Container" | "Marker" - used on create to preset capabilities.
        /// </summary>
        public string? Kind { get; set; }
    }
}
