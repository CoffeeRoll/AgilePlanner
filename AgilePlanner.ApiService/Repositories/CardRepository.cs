using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Repositories.Search;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class CardRepository(ApplicationDbContext context) : RepositoryBase<Card>(context), ICardRepository
    {
        public async Task<IReadOnlyList<Card>> GetByBoardAsync(long boardId)
        {
            // Timeline-marker types (Milestone, and any custom marker) never render as board cards.
            return await _dbSet
                .Where(c => !c.IsDeleted && c.BoardId == boardId
                    && !_context.Set<CardTypeDefinition>().Any(t => t.Id == c.CardTypeId && t.TimelineMarker))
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

        public async Task<IReadOnlyDictionary<long, ContainerCounts>> GetSprintRollupsAsync(long projectId)
        {
            var rows = await _dbSet
                .Where(c => !c.IsDeleted && c.ProjectId == projectId && c.SprintId != null)
                .GroupBy(c => c.SprintId!.Value)
                .Select(g => new
                {
                    SprintId = g.Key,
                    ItemCount = g.Count(),
                    DoneItemCount = g.Count(c => c.CompletedAt != null),
                    TotalPoints = g.Sum(c => c.StoryPoints ?? 0),
                    DonePoints = g.Sum(c => c.CompletedAt != null ? (c.StoryPoints ?? 0) : 0),
                })
                .ToListAsync();

            return rows.ToDictionary(
                r => r.SprintId,
                r => new ContainerCounts(r.ItemCount, r.DoneItemCount, r.TotalPoints, r.DonePoints));
        }

        /// <summary>
        /// What counts as WORK inside an epic: types whose <b>kind</b> is WorkItem, excluding
        /// SUBTASKS (ParentId set) - those carry no EpicId and would otherwise all land in the
        /// no-epic bucket, reporting work as homeless when it belongs to its parent.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Gated on <see cref="CardTypeKind"/>, NOT on <c>CanContainChildren</c>. That flag means
        /// "may hold children", and the built-in <b>Task</b> sets it because tasks host subtasks -
        /// so a <c>!CanContainChildren</c> test silently excluded every Task from every roll-up.
        /// Kind is the question actually being asked: is this a piece of work, a bucket, or a marker?
        /// </para>
        /// <para>
        /// Shared by the roll-up and by the item listing on purpose: a count and a list built from
        /// different predicates is a page that says "14 items" above twelve rows.
        /// </para>
        /// </remarks>
        private IQueryable<Card> EpicWorkItems(long projectId) =>
            _dbSet.Where(c => !c.IsDeleted && c.ProjectId == projectId && c.ParentId == null
                && _context.Set<CardTypeDefinition>().Any(t =>
                    t.Id == c.CardTypeId && t.Kind == CardTypeKind.WorkItem));

        public async Task<IReadOnlyList<Card>> GetDeletedByProjectAsync(long projectId)
        {
            // No !IsDeleted here, on purpose - see the interface. Newest first: the thing you just
            // deleted by mistake is the thing you came here for.
            return await _dbSet
                .Where(c => c.IsDeleted && c.ProjectId == projectId)
                .OrderByDescending(c => c.UpdatedAt)
                .ThenByDescending(c => c.Id)
                .ToListAsync();
        }

        public async Task<Card?> GetDeletedByIdAsync(long id)
            => await _dbSet.FirstOrDefaultAsync(c => c.Id == id && c.IsDeleted);

        public async Task<IReadOnlyList<Card>> GetClosedByProjectAsync(long projectId)
        {
            return await EpicWorkItems(projectId)
                .Where(c => c.CompletedAt != null)
                .OrderByDescending(c => c.CompletedAt)
                .ThenByDescending(c => c.Id)
                .ToListAsync();
        }

        public async Task<IReadOnlyList<Card>> GetEpicItemsAsync(long projectId, long? epicId)
        {
            return await EpicWorkItems(projectId)
                .Where(c => epicId == null ? c.EpicId == null : c.EpicId == epicId)
                .OrderBy(c => c.SortOrder)
                .ThenBy(c => c.Id)
                .ToListAsync();
        }

        public async Task<IReadOnlyDictionary<long, ContainerCounts>> GetEpicRollupsAsync(long projectId)
        {
            // The 0 key is the no-epic bucket, produced by the same grouping as the epic rows so the
            // two can never disagree about the project's totals.
            var rows = await EpicWorkItems(projectId)
                .GroupBy(c => c.EpicId ?? 0)
                .Select(g => new
                {
                    EpicId = g.Key,
                    ItemCount = g.Count(),
                    DoneItemCount = g.Count(c => c.CompletedAt != null),
                    TotalPoints = g.Sum(c => c.StoryPoints ?? 0),
                    DonePoints = g.Sum(c => c.CompletedAt != null ? (c.StoryPoints ?? 0) : 0),
                })
                .ToListAsync();

            return rows.ToDictionary(
                r => r.EpicId,
                r => new ContainerCounts(r.ItemCount, r.DoneItemCount, r.TotalPoints, r.DonePoints));
        }

        public async Task<IReadOnlyList<Card>> GetBySprintAsync(long sprintId)
        {
            return await _dbSet
                .Where(c => !c.IsDeleted && c.SprintId == sprintId)
                .OrderBy(c => c.SortOrder)
                .ThenBy(c => c.Id)
                .ToListAsync();
        }

        /// <summary>
        /// Next-number source: max card Number in a project, INCLUDING soft-deleted cards
        /// so refs are never reused.
        /// </summary>
        public virtual async Task<int> GetMaxNumberAsync(long projectId)
        {
            var query = _dbSet.Where(c => c.ProjectId == projectId);
            if (!await query.AnyAsync())
            {
                return 0;
            }
            return await query.MaxAsync(c => c.Number);
        }

        /// <summary>
        /// Ref lookup ("LAND-1" URLs): the card by project + per-project number.
        /// </summary>
        public async Task<Card?> GetByProjectAndNumberAsync(long projectId, int number)
        {
            return await _dbSet
                .FirstOrDefaultAsync(c => !c.IsDeleted && c.ProjectId == projectId && c.Number == number);
        }

        /// <summary>
        /// Scalar lookup for permission gates - one indexed query, no enrichment.
        /// </summary>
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

        public async Task<IReadOnlyList<Card>> GetByEpicAsync(long epicId)
        {
            return await _dbSet
                .Where(c => !c.IsDeleted && c.EpicId == epicId)
                .ToListAsync();
        }

        public async Task<IReadOnlyList<Card>> GetByParentAsync(long parentId)
        {
            return await _dbSet
                .Where(c => !c.IsDeleted && c.ParentId == parentId)
                .OrderBy(c => c.SortOrder)
                .ThenBy(c => c.Id)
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

        /// <summary>
        /// Cards assigned to a user, limited to the given (accessible) projects.
        /// </summary>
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

        /// <summary>
        /// Backlog = cards in a project not committed to any sprint. Epics are excluded -
        /// they are containers managed on the epics page, not plannable rows - and so are
        /// Milestones, which live on the timeline only.
        /// </summary>
        public async Task<IReadOnlyList<Card>> GetBacklogByProjectAsync(long projectId)
        {
            // Only schedulable types are plannable rows - this excludes epics/milestones and
            // subtasks (managed under their parent), and includes custom work-item types.
            return await _dbSet
                .Where(c => !c.IsDeleted && c.ProjectId == projectId && c.SprintId == null
                    && _context.Set<CardTypeDefinition>().Any(t => t.Id == c.CardTypeId && t.Schedulable))
                .OrderBy(c => c.SortOrder)
                .ThenBy(c => c.Id)
                .ToListAsync();
        }

        /// <summary>
        /// Typeahead search within a project: matches the title (case-insensitive) or the
        /// card number ("42" or "AGP-42"), optionally filtered by type. Capped, so dropdowns never
        /// pull a project's entire card set.
        /// </summary>
        public async Task<IReadOnlyList<Card>> SearchAsync(long projectId, string term, long? typeId, int limit)
        {
            var query = _dbSet.Where(c => !c.IsDeleted && c.ProjectId == projectId);
            if (typeId is not null)
            {
                query = query.Where(c => c.CardTypeId == typeId);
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

        /// <summary>
        /// The time one search command may take. Long enough for any search of a planning
        /// tool's size; short enough that an expensive one fails with a message instead of
        /// holding a connection.
        /// </summary>
        private static readonly TimeSpan SearchTimeout = TimeSpan.FromSeconds(5);

        /// <exception cref="ApiErrorException">When the search outlasts <see cref="SearchTimeout"/>.</exception>
        public async Task<(int Total, IReadOnlyList<Card> Items)> QueryAsync(CardSearch search)
        {
            if (search.ProjectIds.Count == 0)
            {
                return (0, []);
            }
            var compiler = new CardSearchCompiler(_context);
            var query = _dbSet.Where(c => !c.IsDeleted && search.ProjectIds.Contains(c.ProjectId));
            if (search.Where is not null)
            {
                query = query.Where(compiler.Compile(search.Where));
            }
            var page = compiler.Order(query, search.Sort).Skip(search.Offset).Take(search.Limit);

            // Only a relational provider has command timeouts; the in-memory one used by the
            // tests has none to set.
            var relational = _context.Database.IsRelational();
            var previous = relational ? _context.Database.GetCommandTimeout() : null;
            try
            {
                if (relational)
                {
                    _context.Database.SetCommandTimeout(SearchTimeout);
                }
                return (await query.CountAsync(), await page.ToListAsync());
            }
            catch (Exception ex) when (IsTimeout(ex))
            {
                throw new ApiErrorException(SearchErrors.TooSlow());
            }
            finally
            {
                if (relational)
                {
                    _context.Database.SetCommandTimeout(previous);
                }
            }
        }

        public async Task<IReadOnlyList<string>> GetTagsAsync(IReadOnlyCollection<long> projectIds)
        {
            // The lists are flattened here rather than in SQL: a query over the elements of a
            // primitive collection is one the in-memory provider cannot run, and the lists are
            // short.
            var lists = await _dbSet
                .Where(c => !c.IsDeleted && projectIds.Contains(c.ProjectId) && c.Tags.Any())
                .Select(c => c.Tags)
                .ToListAsync();
            return [.. lists.SelectMany(tags => tags).Distinct(StringComparer.Ordinal)];
        }

        public async Task<IReadOnlyList<string>> GetStatesAsync(IReadOnlyCollection<long> projectIds) =>
            await _dbSet
                .Where(c => !c.IsDeleted && projectIds.Contains(c.ProjectId))
                .Select(c => c.State)
                .Distinct()
                .ToListAsync();

        /// <summary>
        /// A command that ran out of time: the client-side timeout, or PostgreSQL cancelling the
        /// statement (SQLSTATE 57014).
        /// </summary>
        private static bool IsTimeout(Exception ex)
        {
            for (var e = ex; e is not null; e = e.InnerException)
            {
                if (e is TimeoutException || e is DbException { SqlState: "57014" })
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Typeahead search across several projects (cross-project linking): same
        /// matching as <see cref="SearchAsync"/> but over every given project.
        /// </summary>
        public async Task<IReadOnlyList<Card>> SearchAcrossAsync(
            IReadOnlyCollection<long> projectIds, string term, long? typeId, int limit)
        {
            var query = _dbSet.Where(c => !c.IsDeleted && projectIds.Contains(c.ProjectId));
            if (typeId is not null)
            {
                query = query.Where(c => c.CardTypeId == typeId);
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

        /// <summary>
        /// Cards in a column+swimlane cell, ordered, to find where a dropped card goes among them.
        /// </summary>
        public async Task<List<Card>> GetByCellOrderedAsync(long? columnId, long? swimlaneId)
        {
            return await _dbSet
                .Where(c => !c.IsDeleted && c.ColumnId == columnId && c.SwimlaneId == swimlaneId)
                .OrderBy(c => c.SortOrder)
                .ThenBy(c => c.Id)
                .ToListAsync();
        }

        public async Task<bool> AnyOfTypeAsync(long cardTypeId)
            => await _dbSet.AnyAsync(c => c.CardTypeId == cardTypeId);

        public async Task SaveChangesAsync() => await _context.SaveChangesAsync();

        /// <summary>
        /// Saves new cards of one project, giving each the next number in it.
        /// </summary>
        public Task AddNumberedAsync(long projectId, IReadOnlyList<Card> cards) => NumberedInsert.SaveAsync(
            _context, cards, () => GetMaxNumberAsync(projectId), ApplicationDbContext.CardNumberIndex);

        public async Task<CardPlacement> ExistingPlacementAsync(CardPlacement named) => new(
            named.BoardId is long board && await _context.Boards.AnyAsync(b => b.Id == board) ? board : null,
            named.ColumnId is long column && await _context.Columns.AnyAsync(c => c.Id == column) ? column : null,
            named.SwimlaneId is long lane && await _context.Swimlanes.AnyAsync(s => s.Id == lane) ? lane : null,
            named.SprintId is long sprint && await _context.Sprints.AnyAsync(s => s.Id == sprint) ? sprint : null);

        public async Task<bool> ClaimVersionAsync(Card card, uint version)
        {
            if (!_context.Database.IsRelational())
            {
                // No rows to hold: the copy just read is all there is to compare with.
                return card.Version == version;
            }

            // An update that changes nothing still takes the row, which is the hold. It also
            // moves the row's version on, which does not matter: the caller is about to save
            // the card anyway, and a refused caller's transaction is rolled back.
            var claimed = await _dbSet
                .Where(c => c.Id == card.Id && c.Version == version)
                .ExecuteUpdateAsync(set => set.SetProperty(c => c.UpdatedAt, c => c.UpdatedAt));
            return claimed == 1;
        }

        /// <summary>
        /// Permanently removes the card row (used when the project opts out of archiving).
        /// </summary>
        public async Task HardDeleteAsync(Card card)
        {
            _dbSet.Remove(card);
            await _context.SaveChangesAsync();
        }

        public async Task<Card?> GetLastInOrderAsync(long projectId, long exceptCardId = 0)
        {
            return await _dbSet
                .Where(c => !c.IsDeleted && c.ProjectId == projectId && c.Id != exceptCardId && c.SortOrder != null)
                .OrderByDescending(c => c.SortOrder)
                .ThenByDescending(c => c.Id)
                .FirstOrDefaultAsync();
        }

        public async Task<Card?> GetNeighbourInOrderAsync(Card anchor, bool before, long exceptCardId)
        {
            // The order is by rank, then by id where two cards share one, as every list reads it.
            var others = _dbSet.Where(c =>
                !c.IsDeleted && c.ProjectId == anchor.ProjectId && c.Id != anchor.Id && c.Id != exceptCardId);
            return before
                ? await others
                    .Where(c => c.SortOrder < anchor.SortOrder || (c.SortOrder == anchor.SortOrder && c.Id < anchor.Id))
                    .OrderByDescending(c => c.SortOrder)
                    .ThenByDescending(c => c.Id)
                    .FirstOrDefaultAsync()
                : await others
                    .Where(c => c.SortOrder > anchor.SortOrder || (c.SortOrder == anchor.SortOrder && c.Id > anchor.Id))
                    .OrderBy(c => c.SortOrder)
                    .ThenBy(c => c.Id)
                    .FirstOrDefaultAsync();
        }
    }
}
