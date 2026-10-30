using System.Collections.Generic;

namespace AgilePlanner.ApiService.Repositories.Search
{
    /// <summary>
    /// A search the card repository can run: which projects, what must hold, in what order, which
    /// page.
    /// </summary>
    /// <remarks>
    /// <see cref="ProjectIds"/> is always the caller's readable scope, narrowed before it gets here.
    /// The condition can only narrow it further, so no condition can reach a project the caller
    /// may not read.
    /// </remarks>
    public sealed class CardSearch
    {
        public required IReadOnlyCollection<long> ProjectIds { get; init; }

        /// <summary>
        /// What every result must pass. Null matches every card in scope.
        /// </summary>
        public CardCondition? Where { get; init; }

        /// <summary>
        /// The sort keys, first to last. Empty means most recently updated first. The card id
        /// breaks every remaining tie, so paging is stable.
        /// </summary>
        public IReadOnlyList<CardSortKey> Sort { get; init; } = [];

        public int Offset { get; init; }

        public int Limit { get; init; } = 50;
    }
}
