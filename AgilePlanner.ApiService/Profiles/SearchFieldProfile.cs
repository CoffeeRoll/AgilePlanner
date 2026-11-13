using AgilePlanner.ApiService.Services.Search;
using AgilePlanner.Dtos.Search;
using AutoMapper;
using System.Linq;
using System.Text.Json;

namespace AgilePlanner.ApiService.Profiles;

/// <summary>
/// The field registry as a client reads it (GET search/fields): enough to offer every field in a
/// builder, with its operators and keywords, without the client naming any field itself
/// (Specs/AdvancedSearch.md D4).
/// </summary>
public class SearchFieldProfile : Profile
{
    public SearchFieldProfile()
    {
        CreateMap<SearchFieldDefinition, SearchFieldDto>()
            .ForMember(d => d.Kind, o => o.MapFrom(f => JsonNamingPolicy.CamelCase.ConvertName(f.Kind.ToString())))
            .ForMember(d => d.Operators, o => o.MapFrom(f =>
                SearchFields.OperatorsFor(f).Order().Select(op => SearchOperatorNames.NameOf(op)).ToList()))
            .ForMember(d => d.Values, o => o.MapFrom(f => SearchFields.FixedValues(f).ToList()))
            .ForMember(d => d.Keywords, o => o.MapFrom(f => SearchFields.Keywords(f).ToList()))
            .ForMember(d => d.Suggested, o => o.MapFrom(f => SearchFields.IsSuggested(f)));

        CreateMap<PluginSearchField, SearchFieldPluginDto>()
            .ForMember(d => d.Provider, o => o.MapFrom(p => p.Contributor.Key))
            .ForMember(d => d.ProviderName, o => o.MapFrom(p => p.Contributor.DisplayName))
            .ForMember(d => d.Label, o => o.MapFrom(p => p.Declared.Label));
    }
}
