using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using AgilePlanner.Dtos.Account;
using AgilePlanner.PluginSdk;
using AutoMapper;
using System;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Typed preferences over generic per-user storage.
/// </summary>
/// <remarks>
/// Validation is the boundary, as in BannerService: the table will store any string under any key,
/// so this is the only thing standing between a request and a row. Each preference is checked against
/// what the deployment actually supports, not merely its shape.
/// </remarks>
public class UserPreferencesService(IUserSettingRepository _settings, IMapper _mapper)
    : IUserPreferencesService
{
    public async Task<UserPreferencesDto> GetAsync(Guid userId)
    {
        var preferences = _mapper.Map<UserPreferencesDto>(await _settings.GetForUserAsync(userId));
        preferences.SupportedLocales = SupportedLocales.All;
        return preferences;
    }

    public async Task<(UserPreferencesDto? Preferences, ApiError? Error)> UpdateAsync(
        Guid userId, UpdateUserPreferencesDto dto)
    {
        string? locale = null;
        if (!string.IsNullOrWhiteSpace(dto.Locale))
        {
            locale = SupportedLocales.Match(dto.Locale);
            if (locale is null)
            {
                // The rejected value is deliberately not echoed. It is free text from the request,
                // and repeating it back would put arbitrary input into a message the UI displays.
                return (null, PreferenceErrors.UnsupportedLanguage(string.Join(", ", SupportedLocales.All)));
            }
        }

        await _settings.SetAsync(userId, UserSettingKeys.Locale, locale);
        return (await GetAsync(userId), null);
    }
}
