namespace AgilePlanner.Dtos.Planner
{
    public class CreateSwimlaneDto
    {
        public long BoardId { get; set; }

        public required string Name { get; set; }

        public int Position { get; set; }
    }
}
