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
    /// <summary>
    /// Banners in two scopes: instance-wide when ProjectId is null, otherwise one project's.
    /// </summary>
    /// <remarks>
    /// Every method here takes the scope explicitly rather than inferring it, because the
    /// dangerous mistake is a query that spans both. An administration list that leaked another
    /// project's notices, or a reorder that renumbered system banners because a project admin
    /// dragged one of their own, would each be an authorization failure wearing the clothes of a
    /// missing WHERE.
    /// </remarks>
    public class BannerRepository(ApplicationDbContext context)
        : HardDeleteRepositoryBase<Banner>(context), IBannerRepository
    {
        /// <summary>
        /// Banners in one scope, in display order, for the administration list.
        /// </summary>
        /// <remarks>
        /// Ordered by SortOrder then Id rather than left unordered: the admin list and the strip
        /// itself must agree, or reordering in one place appears not to work in the other. The Id
        /// tiebreak makes the order total, so two banners sharing a SortOrder do not swap between
        /// requests.
        /// </remarks>
        public async Task<IReadOnlyList<Banner>> GetInScopeAsync(long? projectId) =>
            await _dbSet.AsNoTracking()
                .Include(b => b.Project)
                .Where(b => b.ProjectId == projectId)
                .OrderBy(b => b.SortOrder).ThenBy(b => b.Id)
                .ToListAsync();

        /// <summary>
        /// The banners eligible to be shown to somebody viewing this project: the instance-wide
        /// ones, plus that project's. System banners come first.
        /// </summary>
        /// <remarks>
        /// System banners lead deliberately. They concern the whole deployment - downtime, what
        /// may be stored here - and a project notice pushing one below the fold would bury the
        /// more important of the two. Within each group the administrator's own order applies.
        /// <para>
        /// Passing null returns only the instance-wide banners, which is what somebody on the
        /// dashboard sees: no project is in view, so no project's notices are.
        /// </para>
        /// </remarks>
        public async Task<IReadOnlyList<Banner>> GetActiveForAsync(long? projectId) =>
            await _dbSet.AsNoTracking()
                .Include(b => b.Project)
                .Where(b => b.IsActive && (b.ProjectId == null || b.ProjectId == projectId))
                .OrderBy(b => b.ProjectId == null ? 0 : 1)
                .ThenBy(b => b.SortOrder).ThenBy(b => b.Id)
                .ToListAsync();

        /// <summary>
        /// One past the highest position in use IN THAT SCOPE, so a new banner lands at the end of
        /// its own group rather than at the end of everything.
        /// </summary>
        public async Task<int> NextSortOrderAsync(long? projectId)
        {
            var scope = _dbSet.Where(b => b.ProjectId == projectId);
            return await scope.AnyAsync() ? await scope.MaxAsync(b => b.SortOrder) + 1 : 0;
        }

        /// <summary>
        /// Rewrites positions within one scope, from the given order, first to last.
        /// </summary>
        /// <remarks>
        /// SCOPED, which is the guard that matters: without the filter a project admin reordering
        /// their own banners would renumber the system ones too, and ids they never sent would be
        /// pushed to the end of a list they cannot even see.
        /// <para>
        /// Ids the caller did not mention keep their banners but land after the ones that were
        /// listed, rather than being dropped or renumbered to zero. That is what a client one
        /// banner out of date needs: somebody else adding a banner while a drag was in flight
        /// should not remove it from the ordering.
        /// </para>
        /// <para>
        /// Assigned from the INDEX rather than shuffled, so stored positions are always 0..n-1
        /// with no gaps and no ties, and the order cannot drift into depending on the id tiebreak.
        /// </para>
        /// </remarks>
        public async Task<bool> ReorderAsync(long? projectId, IReadOnlyList<long> ids)
        {
            var scope = await _dbSet.Where(b => b.ProjectId == projectId).ToListAsync();
            var position = ids
                .Select((id, index) => (id, index))
                .ToDictionary(x => x.id, x => x.index);

            foreach (var banner in scope)
            {
                banner.SortOrder = position.TryGetValue(banner.Id, out var index)
                    ? index
                    : ids.Count + scope.IndexOf(banner);
            }

            await _context.SaveChangesAsync();
            return true;
        }
    }
}
