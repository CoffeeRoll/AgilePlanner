namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// Create/edit payload for a project's custom card type. On create, the base
    /// <see cref="Kind"/> presets the type's capabilities (D4); on edit the name, the color and the
    /// checklist rule change (the kind is fixed once cards may already be of the type).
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

        /// <summary>
        /// The level the type sits on, on create. Null for the level its <see cref="Kind"/>
        /// implies: work for a work item, none for a marker, and the lowest level above work for a
        /// container.
        /// </summary>
        public long? LevelId { get; set; }

        /// <summary>
        /// Whether a card of the type must have its checklist done before it closes. Null leaves
        /// it as it is (off for a new type).
        /// </summary>
        public bool? ChecklistBlocksClose { get; set; }
    }
}
