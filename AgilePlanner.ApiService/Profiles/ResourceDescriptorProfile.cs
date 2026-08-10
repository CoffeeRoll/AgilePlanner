using AgilePlanner.Dtos.Resources;
using AgilePlanner.PluginSdk;
using AutoMapper;
using System;

namespace AgilePlanner.ApiService.Profiles;

/// <summary>
/// A resolved-but-unpersisted resource, as the resolve endpoint returns it.
/// </summary>
/// <remarks>
/// Here rather than in AgilePlanner.Profiles because ResourceDescriptor is an SDK type, and that
/// assembly maps domain entities. Referencing the plugin SDK from it to reach one source type
/// would put the plugin contract into the dependency graph of every profile.
/// </remarks>
public class ResourceDescriptorProfile : Profile
{
    public ResourceDescriptorProfile()
    {
        // Id and ProjectId are what a row has and a descriptor does not. The caller supplies the
        // project; the id stays 0 to say "not persisted".
        CreateMap<ResourceDescriptor, ResourceRefDto>()
            .ForMember(d => d.Id, o => o.Ignore())
            .ForMember(d => d.ProjectId, o => o.Ignore())
            .ForMember(d => d.LastSyncedAt,
                o => o.MapFrom(d => d.Synced ? DateTime.UtcNow : (DateTime?)null));
    }
}
