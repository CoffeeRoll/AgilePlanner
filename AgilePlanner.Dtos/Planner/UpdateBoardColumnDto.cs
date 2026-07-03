namespace AgilePlanner.Dtos.Planner
{
    public class UpdateBoardColumnDto
    {
        public required string Name { get; set; }

        public int Position { get; set; }

        public int? WipLimit { get; set; }
    }
}
