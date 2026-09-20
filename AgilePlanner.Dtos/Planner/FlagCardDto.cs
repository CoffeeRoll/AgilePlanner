namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// Board context-menu marker change: each field is applied only when non-null, so a flag
    /// toggle never touches the blocked status and vice versa. Unblocking clears the reason.
    /// </summary>
    public class FlagCardDto
    {
        public bool? IsFlagged { get; set; }

        public bool? IsBlocked { get; set; }

        /// <summary>
        /// Optional note applied when IsBlocked is set to true.
        /// </summary>
        public string? BlockedReason { get; set; }
    }
}
