namespace AgilePlanner.Dtos.Planner
{
    public class BoardColumnDto
    {
        public long Id { get; set; }
        public long BoardId { get; set; }
        public string Name { get; set; } = string.Empty;
        public int Position { get; set; }
        public int? WipLimit { get; set; }

        /// <summary>
        /// The workflow state this column displays; cards are placed by state.
        /// </summary>
        public string? MappedState { get; set; }
    }
}
