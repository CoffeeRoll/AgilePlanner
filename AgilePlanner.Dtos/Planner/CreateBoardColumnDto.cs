namespace AgilePlanner.Dtos.Planner
{
    public class CreateBoardColumnDto
    {
        public long BoardId { get; set; }

        public required string Name { get; set; }

        public int Position { get; set; }

        public int? WipLimit { get; set; }
    }
}
