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
    public class BannerRepository(ApplicationDbContext context)
        : HardDeleteRepositoryBase<Banner>(context), IBannerRepository
    {
        /// <summary>
        /// Every banner, in display order, for the administration list.
        /// </summary>
        /// <remarks>
        /// Ordered by SortOrder then Id rather than left unordered: the admin list and the strip
        /// itself must agree, or reordering in one place appears not to work in the other. The Id
        /// tiebreak makes the order total, so two banners sharing a SortOrder do not swap between
        /// requests.
        /// </remarks>
        public override async Task<IReadOnlyList<Banner>> GetAllAsync() =>
            await _dbSet.AsNoTracking()
                .OrderBy(b => b.SortOrder).ThenBy(b => b.Id)
                .ToListAsync();

        /// <summary>
        /// The banners eligible to be shown, in display order.
        /// </summary>
        public async Task<IReadOnlyList<Banner>> GetActiveAsync() =>
            await _dbSet.AsNoTracking()
                .Where(b => b.IsActive)
                .OrderBy(b => b.SortOrder).ThenBy(b => b.Id)
                .ToListAsync();

        /// <summary>
        /// One past the highest position in use, so a new banner lands at the end of the strip.
        /// </summary>
        public async Task<int> NextSortOrderAsync() =>
            await _dbSet.AnyAsync() ? await _dbSet.MaxAsync(b => b.SortOrder) + 1 : 0;

        /// <summary>
        /// Rewrites positions from the given order, first to last.
        /// </summary>
        /// <remarks>
        /// Ids the caller did not mention keep their banners but are pushed after the ones that
        /// were listed, rather than being dropped or silently renumbered to zero. That is the
        /// behaviour a client which is one banner out of date needs: somebody else adding a
        /// banner while a drag was in flight should not delete it from the ordering.
        /// <para>
        /// Assigned from the INDEX rather than shuffled, so the stored positions are always
        /// 0..n-1 with no gaps and no ties, and the list cannot drift into an order that depends
        /// on the id tiebreak.
        /// </para>
        /// </remarks>
        public async Task<bool> ReorderAsync(IReadOnlyList<long> ids)
        {
            var all = await _dbSet.ToListAsync();
            var position = ids
                .Select((id, index) => (id, index))
                .ToDictionary(x => x.id, x => x.index);

            foreach (var banner in all)
            {
                banner.SortOrder = position.TryGetValue(banner.Id, out var index)
                    ? index
                    : ids.Count + all.IndexOf(banner);
            }

            await _context.SaveChangesAsync();
            return true;
        }

    }
}
