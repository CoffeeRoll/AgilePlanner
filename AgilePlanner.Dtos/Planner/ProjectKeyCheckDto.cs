namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// What key a project would get, answered while the create dialog is still open.
    /// </summary>
    /// <remarks>
    /// Project keys are globally unique and a collision has always been resolved silently - ask for
    /// "AGP" when it is taken and the project is created as "AGP2", with nothing having said so.
    /// This is that same resolution, offered before the decision instead of after it.
    /// </remarks>
    public class ProjectKeyCheckDto
    {
        /// <summary>
        /// The key as asked for, sanitized - or derived from the name when none was.
        /// </summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>
        /// The key that would actually be assigned: <see cref="Key"/>, or it with a
        /// number appended when that is taken.
        /// </summary>
        public string Suggested { get; set; } = string.Empty;

        /// <summary>
        /// Whether <see cref="Key"/> is free. False means <see cref="Suggested"/> differs
        /// from what was asked for.
        /// </summary>
        public bool Available { get; set; }

        /// <summary>
        /// Whether the caller supplied a key at all. A key DERIVED from the name was not
        /// asked for, so an unavailable one is not something to warn about - the dialog just shows
        /// the free key it resolved to.
        /// </summary>
        public bool Requested { get; set; }
    }
}
