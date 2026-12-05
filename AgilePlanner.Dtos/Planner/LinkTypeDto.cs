namespace AgilePlanner.Dtos.Planner
{
    public class LinkTypeDto
    {
        public long Id { get; set; }

        public string ForwardLabel { get; set; } = string.Empty;

        public string ReverseLabel { get; set; } = string.Empty;

        public bool IsBuiltIn { get; set; }

        /// <summary>
        /// Whether the source of a link of this type has to finish before its target can start.
        /// </summary>
        public bool SetsOrder { get; set; }
    }

    public class CreateLinkTypeDto
    {
        public required string ForwardLabel { get; set; }

        /// <summary>
        /// Leave equal to ForwardLabel for symmetric relations.
        /// </summary>
        public required string ReverseLabel { get; set; }

        /// <summary>
        /// Whether the source has to finish before the target can start. Refused for a symmetric
        /// type, which has no direction.
        /// </summary>
        public bool SetsOrder { get; set; }
    }

    public class UpdateLinkTypeDto
    {
        /// <summary>
        /// Whether the source has to finish before the target can start. Refused for a symmetric
        /// type, which has no direction. The labels are not changed here.
        /// </summary>
        public bool SetsOrder { get; set; }
    }
}
