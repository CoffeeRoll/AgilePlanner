namespace AgilePlanner.Dtos.Planner
{
    public class CreateBoardDto
    {
        public long ProjectId { get; set; }

        /// <summary>
        /// Optional. A board no longer requires a name; defaults to "Board".
        /// </summary>
        public string? Name { get; set; }
    }
}
