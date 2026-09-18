namespace AgilePlanner.Dtos.Planner
{
    public class UpdateBoardColumnDto
    {
        public required string Name { get; set; }

        public int Position { get; set; }

        public int? WipLimit { get; set; }

        /// <summary>
        /// The workflow state this column displays; null leaves it unchanged.
        /// </summary>
        public string? MappedState { get; set; }
    }
}
