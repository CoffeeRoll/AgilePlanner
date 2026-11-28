using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// A card's checklist in its new order: every item id, each once.
    /// </summary>
    public class ReorderChecklistDto
    {
        public List<long> ItemIds { get; set; } = new();
    }
}
