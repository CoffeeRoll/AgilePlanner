using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    /// <summary>
    /// A user's own settings.
    /// </summary>
    /// <remarks>
    /// Hard delete, like banners: a cleared preference is the absence of a preference, and keeping a
    /// tombstone row would make "never set" and "set, then cleared" two states that mean the same
    /// thing.
    /// </remarks>
    public class UserSettingRepository(ApplicationDbContext context)
        : HardDeleteRepositoryBase<UserSetting>(context), IUserSettingRepository
    {
        public async Task<List<UserSetting>> GetForUserAsync(Guid userId) =>
            await _dbSet.AsNoTracking()
                .Where(s => s.UserId == userId)
                .ToListAsync();

        public async Task SetAsync(Guid userId, string key, string? value)
        {
            var row = await _dbSet.FirstOrDefaultAsync(s => s.UserId == userId && s.Key == key);

            if (value is null)
            {
                if (row is not null)
                {
                    _dbSet.Remove(row);
                    await _context.SaveChangesAsync();
                }
                return;
            }

            if (row is null)
            {
                _dbSet.Add(new UserSetting
                {
                    UserId = userId,
                    Key = key,
                    Value = value,
                    UpdatedAt = DateTime.UtcNow,
                });
            }
            else
            {
                row.Value = value;
                row.UpdatedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();
        }
    }
}
