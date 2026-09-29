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

        /// <summary>
        /// Saves a banner, showing it again to everyone who had dismissed it.
        /// </summary>
        /// <remarks>
        /// EVERY EDIT CLEARS THE DISMISSALS, deliberately, and the simplicity is the point. An
        /// edited banner is a banner an administrator has just decided something about, and the
        /// people who dismissed the old one are exactly the people who have not seen that
        /// decision. The alternative - clearing only when the text differs - means an
        /// administrator has to predict which edits re-show it, and "I changed the colour and
        /// nobody saw it" is a worse surprise than seeing a notice twice.
        /// <para>
        /// It also subsumes the case this started as: turning dismissible OFF left a banner
        /// hidden from the readers who had already dismissed it, so the switch meant "nobody may
        /// hide it from here on" rather than "everyone sees this".
        /// </para>
        /// <para>
        /// Here rather than in the service so it holds for every caller, and in the same
        /// SaveChanges as the banner itself so a banner cannot end up saved with its old
        /// dismissals still standing. Reordering does NOT come through here, so dragging the
        /// strip around is not an edit and does not re-show anything.
        /// </para>
        /// </remarks>
        public override async Task<Banner> UpdateAsync(Banner banner)
        {
            var stale = await _context.BannerDismissals
                .Where(d => d.BannerId == banner.Id)
                .ToListAsync();
            if (stale.Count > 0)
            {
                _context.BannerDismissals.RemoveRange(stale);
            }

            return await base.UpdateAsync(banner);
        }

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
