using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using AgilePlanner.Dtos.Account;
using AutoMapper;

namespace AgilePlanner.Profiles
{
    /// <summary>
    /// A user's stored settings, as the typed preferences the API exposes.
    /// </summary>
    /// <remarks>
    /// From a LIST of rows to one object, because the storage is key/value and the contract is not.
    /// Choosing which row feeds which member is shape work, so it belongs here
    /// (Specs/CodeStandards.md 2.3).
    /// <para>
    /// SupportedLocales is not. It describes the deployment rather than anything in the rows, so it
    /// is enrichment and the service fills it.
    /// </para>
    /// </remarks>
    public class UserPreferencesProfile : Profile
    {
        public UserPreferencesProfile()
        {
            CreateMap<List<UserSetting>, UserPreferencesDto>()
                .ConvertUsing((rows, _) => new UserPreferencesDto
                {
                    Locale = rows.FirstOrDefault(r => r.Key == UserSettingKeys.Locale)?.Value,
                });
        }
    }
}
