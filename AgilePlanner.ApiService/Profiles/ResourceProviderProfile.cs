using AgilePlanner.Dtos.Planner;
using AgilePlanner.PluginSdk;
using AutoMapper;

namespace AgilePlanner.ApiService.Profiles;

/// <summary>
/// What a resource provider offers, as the resource picker is sent it: the provider itself, a
/// search hit, and a resource's body.
/// </summary>
/// <remarks>
/// Here rather than in AgilePlanner.Profiles because the source types are the plugin SDK's.
/// </remarks>
public class ResourceProviderProfile : Profile
{
    public ResourceProviderProfile()
    {
        CreateMap<IResourceProvider, ResourceProviderDto>();

        CreateMap<ResourceContent, ResourceContentDto>();

        // The descriptor becomes an unsaved resource through ResourceDescriptorProfile. The
        // caller supplies its project.
        CreateMap<ResourceSearchHit, ResourceSearchResultDto>()
            .ForMember(d => d.Resource, o => o.MapFrom(h => h.Descriptor));
    }
}
