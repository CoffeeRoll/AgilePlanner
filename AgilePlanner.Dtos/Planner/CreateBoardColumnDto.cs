namespace AgilePlanner.Dtos.Planner
{
    public class CreateBoardColumnDto
    {
        public long BoardId { get; set; }

        public required string Name { get; set; }

        public int Position { get; set; }

        public int? WipLimit { get; set; }

        /// <summary>
        /// The workflow state this column displays; defaults to the column name.
        /// </summary>
        public string? MappedState { get; set; }
    }
}
