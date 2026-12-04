namespace AgilePlanner.Dtos.Planner
{
    public class CardLinkDto
    {
        public long Id { get; set; }

        /// <summary>
        /// The relation kind; labels come from the project's link types.
        /// </summary>
        public long LinkTypeId { get; set; }

        public long SourceCardId { get; set; }
        public string SourceRef { get; set; } = string.Empty;
        public string SourceTitle { get; set; } = string.Empty;

        public long TargetCardId { get; set; }
        public string TargetRef { get; set; } = string.Empty;
        public string TargetTitle { get; set; } = string.Empty;
    }

    public class CreateCardLinkDto
    {
        public long SourceCardId { get; set; }

        public long TargetCardId { get; set; }

        /// <summary>
        /// The relation kind; must be a built-in or a type visible to the cards' project.
        /// </summary>
        public long LinkTypeId { get; set; }
    }

    public class UpdateCardLinkDto
    {
        /// <summary>
        /// The relation kind; must be a built-in or a type visible to the cards' project.
        /// </summary>
        public long LinkTypeId { get; set; }

        /// <summary>
        /// True swaps the source and the target.
        /// </summary>
        public bool Reverse { get; set; }
    }
}
