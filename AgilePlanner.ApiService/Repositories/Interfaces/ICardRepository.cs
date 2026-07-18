using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    /// <summary>Filters for the advanced card search. ProjectIds is the ACCESS SCOPE — the
    /// caller must have resolved it to projects the user may read before querying.</summary>
    public sealed class CardQuery
    {
        public required IReadOnlyCollection<long> ProjectIds { get; init; }
        /// <summary>Matches the title (contains) or a card ref/number ("AGP-42" or "42").</summary>
        public string? Term { get; init; }
        public CardType? Type { get; init; }
        /// <summary>Workflow state name (case-insensitive exact match).</summary>
        public string? State { get; init; }
        public Guid? AssignedUserId { get; init; }
        /// <summary>Exact tag match.</summary>
        public string? Tag { get; init; }
        /// <summary>updated (default) | created | due | priority | title.</summary>
        public string? Sort { get; init; }
        public bool Descending { get; init; } = true;
        public int Offset { get; init; }
        public int Limit { get; init; } = 50;
    }

    public interface ICardRepository : IRepository<Card>
    {
        /// <summary>Advanced search: filters + sort + paging. Returns the pre-paging total
        /// alongside the page.</summary>
        Task<(int Total, IReadOnlyList<Card> Items)> QueryAsync(CardQuery query);
        Task<long?> GetProjectIdAsync(long cardId);
        Task<IReadOnlyList<Card>> GetBacklogByProjectAsync(long projectId);
        Task<IReadOnlyList<Card>> GetByAssigneeAsync(Guid userId, IReadOnlyCollection<long> projectIds);
        Task<IReadOnlyList<Card>> GetByBoardAsync(long boardId);
        Task<List<Card>> GetByCellOrderedAsync(long? columnId, long? swimlaneId);
        Task<IReadOnlyList<Card>> GetByIdsAsync(IReadOnlyCollection<long> ids);
        Task<IReadOnlyList<Card>> GetByProjectAsync(long projectId);
        /// <summary>The card by project + per-project number (ref lookup, e.g. "LAND-1").</summary>
        Task<Card?> GetByProjectAndNumberAsync(long projectId, int number);
        Task<IReadOnlyList<Card>> GetByProjectsAsync(IReadOnlyCollection<long> projectIds);
        /// <summary>Cards (any project) whose ProgramEpicId points at the given ProgramEpic.</summary>
        Task<IReadOnlyList<Card>> GetByProgramEpicAsync(long programEpicId);
        Task<IReadOnlyList<Card>> GetBySprintAsync(long sprintId);
        Task<int> GetMaxNumberAsync(long projectId);
        Task<long> GetMaxSortOrderAsync(long? columnId);
        Task HardDeleteAsync(Card card);
        Task SaveChangesAsync();
        Task<IReadOnlyList<Card>> SearchAsync(long projectId, string term, CardType? type, int limit);
        Task<IReadOnlyList<Card>> SearchAcrossAsync(IReadOnlyCollection<long> projectIds, string term, CardType? type, int limit);
    }
}