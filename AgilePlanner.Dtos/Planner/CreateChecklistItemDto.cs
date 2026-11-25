namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// A new line for a card's checklist. It is added at the end, open.
    /// </summary>
    public class CreateChecklistItemDto
    {
        public string Title { get; set; } = string.Empty;
    }
}
