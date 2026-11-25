namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// A card type and its capabilities, as served to the client. Today these are the built-in
    /// types; the custom-type step adds project-defined ones alongside. Behavior on the client
    /// should be gated by the capability flags, not by checking specific type values.
    /// </summary>
    public class CardTypeDefinitionDto
    {
        /// <summary>
        /// The card's numeric type (matches CardDto.Type). For built-ins this is the
        /// enum value; custom types will carry their own identity.
        /// </summary>
        public int Type { get; set; }

        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Chip color (hex).
        /// </summary>
        public string Color { get; set; } = string.Empty;

        /// <summary>
        /// "WorkItem" | "Container" | "Marker".
        /// </summary>
        public string Kind { get; set; } = string.Empty;

        public bool IsBuiltIn { get; set; }

        // ---- capabilities ----
        public bool Schedulable { get; set; }
        public bool TimelineMarker { get; set; }
        public bool CanContainChildren { get; set; }
        public bool RollUpCompletion { get; set; }
        public int? Level { get; set; }

        /// <summary>
        /// A card of this type cannot be closed while any line of its checklist is open.
        /// </summary>
        public bool ChecklistBlocksClose { get; set; }
    }
}
