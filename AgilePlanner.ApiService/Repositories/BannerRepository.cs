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

        public async Task<IReadOnlyList<long>> GetDismissedIdsAsync(Guid userId) =>
            await _context.BannerDismissals.AsNoTracking()
                .Where(d => d.UserId == userId)
                .Select(d => d.BannerId)
                .ToListAsync();

        /// <summary>
        /// Records a dismissal, refusing banners that are not dismissible.
        /// </summary>
        /// <remarks>
        /// The guard is here rather than at the call site so it holds for every caller. A banner
        /// marked non-dismissible is usually the one that matters most, and a dismissal written
        /// for it cannot be undone from the UI.
        /// <para>
        /// Dismissing twice is not an error - a second click, or two tabs, should not produce a
        /// duplicate-key failure the user has to read.
        /// </para>
        /// </remarks>
        public async Task<bool> DismissAsync(long bannerId, Guid userId)
        {
            var banner = await _dbSet.AsNoTracking()
                .FirstOrDefaultAsync(b => b.Id == bannerId);
            if (banner is null || !banner.IsDismissible)
            {
                return false;
            }

            var already = await _context.BannerDismissals
                .AnyAsync(d => d.BannerId == bannerId && d.UserId == userId);
            if (already)
            {
                return true;
            }

            _context.BannerDismissals.Add(new BannerDismissal
            {
                BannerId = bannerId,
                UserId = userId,
                DismissedAt = DateTimeOffset.UtcNow,
            });
            await _context.SaveChangesAsync();
            return true;
        }
    }
}
