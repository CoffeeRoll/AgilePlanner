using System;

namespace AgilePlanner.Dtos.Planner
{
    public class CardCommentDto
    {
        public long Id { get; set; }
        public long CardId { get; set; }
        public string Body { get; set; } = string.Empty;
        public string AuthorName { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }
}
