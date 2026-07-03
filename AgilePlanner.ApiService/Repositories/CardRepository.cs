using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class CardRepository(ApplicationDbContext context) : RepositoryBase<Card>(context)
    {
        public async Task<IReadOnlyList<Card>> GetByBoardAsync(long boardId)
        {
            return await _dbSet
                .Where(c => !c.IsDeleted && c.BoardId == boardId)
                .OrderBy(c => c.SortOrder)
                .ToListAsync();
        }

        public async Task<IReadOnlyList<Card>> GetByProjectAsync(long projectId)
        {
            return await _dbSet
                .Where(c => !c.IsDeleted && c.ProjectId == projectId)
                .OrderBy(c => c.SortOrder)
                .ToListAsync();
        }

        public async Task<IReadOnlyList<Card>> GetBySprintAsync(long sprintId)
        {
            return await _dbSet
                .Where(c => !c.IsDeleted && c.SprintId == sprintId)
                .OrderBy(c => c.SortOrder)
                .ToListAsync();
        }

        /// <summary>Next-number source: max card Number in a project, INCLUDING soft-deleted cards
        /// so refs are never reused.</summary>
        public async Task<int> GetMaxNumberAsync(long projectId)
        {
            var query = _dbSet.Where(c => c.ProjectId == projectId);
            if (!await query.AnyAsync())
            {
                return 0;
            }
            return await query.MaxAsync(c => c.Number);
        }

        public async Task<IReadOnlyList<Card>> GetByIdsAsync(IReadOnlyCollection<long> ids)
        {
            if (ids.Count == 0)
            {
                return [];
            }
            return await _dbSet
                .Where(c => !c.IsDeleted && ids.Contains(c.Id))
                .ToListAsync();
        }

        /// <summary>Cards assigned to a user, limited to the given (accessible) projects.</summary>
        public async Task<IReadOnlyList<Card>> GetByAssigneeAsync(Guid userId, IReadOnlyCollection<long> projectIds)
        {
            if (projectIds.Count == 0)
            {
                return [];
            }
            return await _dbSet
                .Where(c => !c.IsDeleted && c.AssignedUserId == userId && projectIds.Contains(c.ProjectId))
                .OrderBy(c => c.SortOrder)
                .ToListAsync();
        }

        /// <summary>Backlog = cards in a project not committed to any sprint. Epics are excluded —
        /// they are containers managed on the epics page, not plannable rows.</summary>
        public async Task<IReadOnlyList<Card>> GetBacklogByProjectAsync(long projectId)
        {
            return await _dbSet
                .Where(c => !c.IsDeleted && c.ProjectId == projectId && c.SprintId == null && c.Type != CardType.Epic)
                .OrderBy(c => c.SortOrder)
                .ToListAsync();
        }

        /// <summary>Cards in a column+swimlane cell, ordered, for recomputing sort order on drag-and-drop.</summary>
        public async Task<List<Card>> GetByCellOrderedAsync(long? columnId, long? swimlaneId)
        {
            return await _dbSet
                .Where(c => !c.IsDeleted && c.ColumnId == columnId && c.SwimlaneId == swimlaneId)
                .OrderBy(c => c.SortOrder)
                .ToListAsync();
        }

        public async Task SaveChangesAsync() => await _context.SaveChangesAsync();

        /// <summary>Permanently removes the card row (used when the project opts out of archiving).</summary>
        public async Task HardDeleteAsync(Card card)
        {
            _dbSet.Remove(card);
            await _context.SaveChangesAsync();
        }

        public async Task<long> GetMaxSortOrderAsync(long? columnId)
        {
            var query = _dbSet.Where(c => !c.IsDeleted && c.ColumnId == columnId);
            if (!await query.AnyAsync())
            {
                return 0;
            }

            return await query.MaxAsync(c => c.SortOrder ?? 0);
        }
    }
}
