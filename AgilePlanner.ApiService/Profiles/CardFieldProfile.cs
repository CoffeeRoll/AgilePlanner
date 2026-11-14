using AgilePlanner.Dtos.Planner;
using AgilePlanner.PluginSdk;
using AutoMapper;

namespace AgilePlanner.ApiService.Profiles;

/// <summary>
/// The card fields a plugin contributes, as the card editor is sent them.
/// </summary>
/// <remarks>
/// Here rather than in AgilePlanner.Profiles because the source types are the plugin SDK's.
/// </remarks>
public class CardFieldProfile : Profile
{
    public CardFieldProfile()
    {
        CreateMap<ICardFieldContributor, CardFieldContributorDto>()
            .ForMember(d => d.Provider, o => o.MapFrom(c => c.Key))
            .ForMember(d => d.ProviderName, o => o.MapFrom(c => c.DisplayName))
            // Contributors live in their plugin's assembly, which is named for its package.
            .ForMember(d => d.Package,
                o => o.MapFrom((c, _) => c.GetType().Assembly.GetName().Name ?? string.Empty));

        CreateMap<CardFieldDefinition, CardFieldDefinitionDto>()
            // No options is not the same as an empty list of them: only a select has any.
            .ForMember(d => d.Options, o => o.AllowNull());
    }
}
