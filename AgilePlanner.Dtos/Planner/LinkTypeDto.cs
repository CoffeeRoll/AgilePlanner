namespace AgilePlanner.Dtos.Planner
{
    public class LinkTypeDto
    {
        public long Id { get; set; }

        public string ForwardLabel { get; set; } = string.Empty;

        public string ReverseLabel { get; set; } = string.Empty;

        public bool IsBuiltIn { get; set; }
    }

    public class CreateLinkTypeDto
    {
        public required string ForwardLabel { get; set; }

        /// <summary>
        /// Leave equal to ForwardLabel for symmetric relations.
        /// </summary>
        public required string ReverseLabel { get; set; }
    }
}
