using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface ICardRepository : IRepository<Card>
    {
        Task<long?> GetProjectIdAsync(long cardId);
        Task<IReadOnlyList<Card>> GetBacklogByProjectAsync(long projectId);
        Task<IReadOnlyList<Card>> GetByAssigneeAsync(Guid userId, IReadOnlyCollection<long> projectIds);
        Task<IReadOnlyList<Card>> GetByBoardAsync(long boardId);
        Task<List<Card>> GetByCellOrderedAsync(long? columnId, long? swimlaneId);
        Task<IReadOnlyList<Card>> GetByIdsAsync(IReadOnlyCollection<long> ids);
        Task<IReadOnlyList<Card>> GetByProjectAsync(long projectId);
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