using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class CardRepository(ApplicationDbContext context) : RepositoryBase<Card>(context), ICardRepository
    {
        public async Task<IReadOnlyList<Card>> GetByBoardAsync(long boardId)
        {
            // Milestones are timeline markers — they never render as board cards.
            return await _dbSet
                .Where(c => !c.IsDeleted && c.BoardId == boardId && c.Type != CardType.Milestone)
                .OrderBy(c => c.SortOrder)
                .ThenBy(c => c.Id)
                .ToListAsync();
        }

        public async Task<IReadOnlyList<Card>> GetByProjectAsync(long projectId)
        {
            return await _dbSet
                .Where(c => !c.IsDeleted && c.ProjectId == projectId)
                .OrderBy(c => c.SortOrder)
                .ThenBy(c => c.Id)
                .ToListAsync();
        }

        public async Task<IReadOnlyList<Card>> GetBySprintAsync(long sprintId)
        {
            return await _dbSet
                .Where(c => !c.IsDeleted && c.SprintId == sprintId)
                .OrderBy(c => c.SortOrder)
                .ThenBy(c => c.Id)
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

        /// <summary>Scalar lookup for permission gates — one indexed query, no enrichment.</summary>
        public async Task<long?> GetProjectIdAsync(long cardId)
        {
            var ids = await _dbSet.AsNoTracking()
                .Where(c => c.Id == cardId)
                .Select(c => (long?)c.ProjectId)
                .ToListAsync();
            return ids.Count > 0 ? ids[0] : null;
        }

        public async Task<IReadOnlyList<Card>> GetByProjectsAsync(IReadOnlyCollection<long> projectIds)
        {
            if (projectIds.Count == 0)
            {
                return [];
            }
            return await _dbSet
                .Where(c => !c.IsDeleted && projectIds.Contains(c.ProjectId))
                .OrderBy(c => c.SortOrder)
                .ThenBy(c => c.Id)
                .ToListAsync();
        }

        public async Task<IReadOnlyList<Card>> GetByProgramEpicAsync(long programEpicId)
        {
            return await _dbSet
                .Where(c => !c.IsDeleted && c.ProgramEpicId == programEpicId)
                .ToListAsync();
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
                .ThenBy(c => c.Id)
                .ToListAsync();
        }

        /// <summary>Backlog = cards in a project not committed to any sprint. Epics are excluded —
        /// they are containers managed on the epics page, not plannable rows — and so are
        /// Milestones, which live on the timeline only.</summary>
        public async Task<IReadOnlyList<Card>> GetBacklogByProjectAsync(long projectId)
        {
            return await _dbSet
                .Where(c => !c.IsDeleted && c.ProjectId == projectId && c.SprintId == null
                    && c.Type != CardType.Epic && c.Type != CardType.Milestone)
                .OrderBy(c => c.SortOrder)
                .ThenBy(c => c.Id)
                .ToListAsync();
        }

        /// <summary>Typeahead search within a project: matches the title (case-insensitive) or the
        /// card number ("42" or "AGP-42"), optionally filtered by type. Capped, so dropdowns never
        /// pull a project's entire card set.</summary>
        public async Task<IReadOnlyList<Card>> SearchAsync(long projectId, string term, CardType? type, int limit)
        {
            var query = _dbSet.Where(c => !c.IsDeleted && c.ProjectId == projectId);
            if (type is not null)
            {
                query = query.Where(c => c.Type == type);
            }

            var t = term.Trim().ToLower();
            if (t.Length > 0)
            {
                // "AGP-42" or a bare "42" also matches by card number.
                var dash = t.LastIndexOf('-');
                int? number = int.TryParse(dash >= 0 ? t[(dash + 1)..] : t, out var parsed) ? parsed : null;
                query = query.Where(c => c.Title.ToLower().Contains(t) || (number != null && c.Number == number));
            }

            return await query
                .OrderBy(c => c.SortOrder)
                .ThenBy(c => c.Id)
                .Take(limit)
                .ToListAsync();
        }

        /// <summary>Typeahead search across several projects (cross-project linking): same
        /// matching as <see cref="SearchAsync"/> but over every given project.</summary>
        public async Task<IReadOnlyList<Card>> SearchAcrossAsync(
            IReadOnlyCollection<long> projectIds, string term, CardType? type, int limit)
        {
            var query = _dbSet.Where(c => !c.IsDeleted && projectIds.Contains(c.ProjectId));
            if (type is not null)
            {
                query = query.Where(c => c.Type == type);
            }

            var t = term.Trim().ToLower();
            if (t.Length > 0)
            {
                var dash = t.LastIndexOf('-');
                int? number = int.TryParse(dash >= 0 ? t[(dash + 1)..] : t, out var parsed) ? parsed : null;
                query = query.Where(c => c.Title.ToLower().Contains(t) || (number != null && c.Number == number));
            }

            return await query
                .OrderBy(c => c.ProjectId)
                .ThenBy(c => c.SortOrder)
                .ThenBy(c => c.Id)
                .Take(limit)
                .ToListAsync();
        }

        /// <summary>Cards in a column+swimlane cell, ordered, for recomputing sort order on drag-and-drop.</summary>
        public async Task<List<Card>> GetByCellOrderedAsync(long? columnId, long? swimlaneId)
        {
            return await _dbSet
                .Where(c => !c.IsDeleted && c.ColumnId == columnId && c.SwimlaneId == swimlaneId)
                .OrderBy(c => c.SortOrder)
                .ThenBy(c => c.Id)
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
