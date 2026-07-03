namespace AgilePlanner.Dtos.Planner
{
    public class CreateCommentDto
    {
        public long CardId { get; set; }
        public required string Body { get; set; }
    }
}
