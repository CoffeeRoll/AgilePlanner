using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    /// <summary>
    /// Per-user key/value settings. Every method takes the user explicitly, so no query can span users
    /// by omission.
    /// </summary>
    public interface IUserSettingRepository
    {
        Task<List<UserSetting>> GetForUserAsync(Guid userId);

        /// <summary>
        /// Stores <paramref name="value"/> under <paramref name="key"/>, or removes the row when it is
        /// null. Removing a setting that was never stored is not an error.
        /// </summary>
        Task SetAsync(Guid userId, string key, string? value);
    }
}
