namespace AgilePlanner.Dtos.Planner
{
    public class CreateBoardDto
    {
        public long ProjectId { get; set; }

        /// <summary>
        /// Optional. Defaults to "Board".
        /// </summary>
        public string? Name { get; set; }
    }
}
