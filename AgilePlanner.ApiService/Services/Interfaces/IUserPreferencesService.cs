using AgilePlanner.ApiService.Errors;
using AgilePlanner.Dtos.Account;
using AgilePlanner.PluginSdk;
using System;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    /// <summary>
    /// A user's own preferences. Callers pass the id of the REQUESTING user; nothing here takes
    /// somebody else's, because nothing should be able to read or change another person's settings.
    /// </summary>
    public interface IUserPreferencesService
    {
        Task<UserPreferencesDto> GetAsync(Guid userId);

        /// <summary>
        /// Replaces the user's preferences. Error is set, and nothing is stored, when a value is not
        /// one this deployment accepts.
        /// </summary>
        Task<(UserPreferencesDto? Preferences, ApiError? Error)> UpdateAsync(
            Guid userId, UpdateUserPreferencesDto dto);
    }
}
