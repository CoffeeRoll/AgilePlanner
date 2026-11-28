namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// A change to one checklist line. A member left null is left as it is, so ticking an item
    /// off sends only <see cref="IsDone"/>.
    /// </summary>
    public class UpdateChecklistItemDto
    {
        public string? Title { get; set; }
        public bool? IsDone { get; set; }
    }
}
