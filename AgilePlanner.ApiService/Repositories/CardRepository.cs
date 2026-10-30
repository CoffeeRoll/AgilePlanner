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
        public async Task<int> GetMaxNumberAsync(long projectId)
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
        /// Advanced search (the /search page): every filter optional, term matching
        /// like <see cref="SearchAsync"/>, stable sort, and offset/limit paging with a
        /// pre-paging total for "N results".
        /// </summary>
        public async Task<(int Total, IReadOnlyList<Card> Items)> QueryAsync(CardQuery q)
        {
            if (q.ProjectIds.Count == 0)
            {
                return (0, new List<Card>());
            }
            var query = _dbSet.Where(c => !c.IsDeleted && q.ProjectIds.Contains(c.ProjectId));
            if (q.TypeId is not null)
            {
                query = query.Where(c => c.CardTypeId == q.TypeId);
            }
            if (!string.IsNullOrWhiteSpace(q.State))
            {
                var state = q.State.Trim().ToLower();
                query = query.Where(c => c.State.ToLower() == state);
            }
            if (q.AssignedUserId is not null)
            {
                query = query.Where(c => c.AssignedUserId == q.AssignedUserId);
            }
            if (!string.IsNullOrWhiteSpace(q.Tag))
            {
                var tag = q.Tag.Trim();
                query = query.Where(c => c.Tags.Contains(tag));
            }
            var t = (q.Term ?? string.Empty).Trim().ToLower();
            if (t.Length > 0)
            {
                var dash = t.LastIndexOf('-');
                int? number = int.TryParse(dash >= 0 ? t[(dash + 1)..] : t, out var parsed) ? parsed : null;
                query = query.Where(c => c.Title.ToLower().Contains(t) || (number != null && c.Number == number));
            }

            // Nullable sort keys put the undated/unprioritized/unassigned rows last in either
            // direction. Every sortable column in the UI has a case here.
            // The assignee key is the correlated subquery INLINE (a lambda in a local would
            // be a delegate, which EF can't translate) and sorts on first name falling back
            // to username - the same leading token the table displays.
            // TODO: Implement a more robust search/sort system that can handle multiple sort keys, e.g. "sort by state then by due date".
            query = (q.Sort, q.Descending) switch
            {
                ("ref", false) => query.OrderBy(c => c.ProjectId).ThenBy(c => c.Number),
                ("ref", true) => query.OrderByDescending(c => c.ProjectId).ThenByDescending(c => c.Number),
                ("type", false) => query.OrderBy(c => c.CardTypeId),
                ("type", true) => query.OrderByDescending(c => c.CardTypeId),
                ("state", false) => query.OrderBy(c => c.State),
                ("state", true) => query.OrderByDescending(c => c.State),
                ("assignee", false) => query
                    .OrderBy(c => c.AssignedUserId == null)
                    .ThenBy(c => _context.Users.Where(u => u.Id == c.AssignedUserId).Select(u => u.FirstName ?? u.Username).FirstOrDefault())
                    .ThenBy(c => _context.Users.Where(u => u.Id == c.AssignedUserId).Select(u => u.LastName).FirstOrDefault()),
                ("assignee", true) => query
                    .OrderBy(c => c.AssignedUserId == null)
                    .ThenByDescending(c => _context.Users.Where(u => u.Id == c.AssignedUserId).Select(u => u.FirstName ?? u.Username).FirstOrDefault())
                    .ThenByDescending(c => _context.Users.Where(u => u.Id == c.AssignedUserId).Select(u => u.LastName).FirstOrDefault()),
                ("created", false) => query.OrderBy(c => c.CreatedAt),
                ("created", true) => query.OrderByDescending(c => c.CreatedAt),
                ("due", false) => query.OrderBy(c => c.DueDate == null).ThenBy(c => c.DueDate),
                ("due", true) => query.OrderBy(c => c.DueDate == null).ThenByDescending(c => c.DueDate),
                ("priority", false) => query.OrderBy(c => c.Priority == null).ThenBy(c => c.Priority),
                ("priority", true) => query.OrderBy(c => c.Priority == null).ThenByDescending(c => c.Priority),
                ("title", false) => query.OrderBy(c => c.Title),
                ("title", true) => query.OrderByDescending(c => c.Title),
                (_, false) => query.OrderBy(c => c.UpdatedAt),
                _ => query.OrderByDescending(c => c.UpdatedAt),
            };

            var total = await query.CountAsync();

            var items = await ((IOrderedQueryable<Card>)query).ThenBy(c => c.Id)
                .Skip(q.Offset)
                .Take(q.Limit)
                .ToListAsync();
            return (total, items);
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
        /// Cards in a column+swimlane cell, ordered, for recomputing sort order on drag-and-drop.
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

        public async Task AddRangeAsync(IReadOnlyCollection<Card> cards)
        {
            if (cards.Count == 0)
            {
                return;
            }
            await _dbSet.AddRangeAsync(cards);
            await _context.SaveChangesAsync();
        }

        /// <summary>
        /// Permanently removes the card row (used when the project opts out of archiving).
        /// </summary>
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
