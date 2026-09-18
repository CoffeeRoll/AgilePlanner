using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// One page of advanced-search results (GET cards/query).
    /// </summary>
    public class QueryCardsResultDto
    {
        /// <summary>
        /// Total matches before paging, for "N results" and load-more.
        /// </summary>
        public int Total { get; set; }

        public List<CardDto> Items { get; set; } = new();
    }
}
