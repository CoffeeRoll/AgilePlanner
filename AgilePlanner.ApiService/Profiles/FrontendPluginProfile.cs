using AgilePlanner.ApiService.Resources;
using AgilePlanner.Dtos.Plugins;
using AutoMapper;

namespace AgilePlanner.ApiService.Profiles;

/// <summary>
/// A plugin's frontend manifest, as the app is sent it while booting.
/// </summary>
public class FrontendPluginProfile : Profile
{
    public FrontendPluginProfile()
    {
        CreateMap<FrontendPluginManifest, FrontendPluginDto>()
            // Where the bundle is served from, not the file name the build wrote.
            .ForMember(d => d.Entry, o => o.MapFrom(m => $"/api/v1/plugins/{m.Id}/web/{m.Entry}"))
            .ForMember(d => d.Integrity, o => o.MapFrom(m => m.Integrity ?? ""))
            .ForMember(d => d.Sdk, o => o.MapFrom(m => m.Sdk ?? ""))
            .ForMember(d => d.Version, o => o.MapFrom(m => m.Version ?? ""))
            // The backend package the bundle shipped with, which the manifest does not name.
            .ForMember(d => d.Package, o => o.Ignore());
    }
}
