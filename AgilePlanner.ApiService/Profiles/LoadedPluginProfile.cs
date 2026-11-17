using AgilePlanner.ApiService.Resources;
using AgilePlanner.Dtos.Planner;
using AgilePlanner.Dtos.Plugins;
using AutoMapper;

namespace AgilePlanner.ApiService.Profiles;

/// <summary>
/// What a loaded plugin says about itself, for the system's plugin list and for a project's.
/// </summary>
/// <remarks>
/// Only what the plugin declares is mapped. Whether it is enabled, what it has been granted and
/// what a project withholds are read per request, so the controllers fill those members.
/// </remarks>
public class LoadedPluginProfile : Profile
{
    public LoadedPluginProfile()
    {
        // A plugin that asks for nothing has no manifest. AutoMapper stops at the null and leaves
        // the lists empty and the flag false, which is what asking for nothing means.
        CreateMap<LoadedPlugin, PluginStateDto>()
            // Three parts: assembly versions are always four, and the fourth is noise here.
            .ForMember(d => d.Version, o => o.MapFrom((p, _) => p.Assembly.GetName().Version?.ToString(3)))
            .ForMember(d => d.RequiredCapabilities, o => o.MapFrom(p => p.Capabilities!.Required))
            .ForMember(d => d.OptionalCapabilities, o => o.MapFrom(p => p.Capabilities!.Optional))
            .ForMember(d => d.RequiresSystemActor, o => o.MapFrom(p => p.Capabilities!.RequiresSystemActor))
            .ForMember(d => d.CapabilityRationale, o => o.MapFrom(p => p.Capabilities!.Rationale))
            .ForMember(d => d.Enabled, o => o.Ignore())
            .ForMember(d => d.ProviderKeys, o => o.Ignore())
            .ForMember(d => d.GrantedCapabilities, o => o.Ignore())
            .ForMember(d => d.AutoGranted, o => o.Ignore())
            .ForMember(d => d.CapabilitiesNeedingApproval, o => o.Ignore())
            .ForMember(d => d.NeedsReapproval, o => o.Ignore());

        CreateMap<LoadedPlugin, ProjectPluginDto>()
            .ForMember(d => d.RequiresSystemActor, o => o.MapFrom(p => p.Capabilities!.RequiresSystemActor))
            .ForMember(d => d.Enabled, o => o.Ignore())
            .ForMember(d => d.EffectiveCapabilities, o => o.Ignore())
            .ForMember(d => d.WithheldCapabilities, o => o.Ignore())
            .ForMember(d => d.SystemActorAllowed, o => o.Ignore());
    }
}
