using AgilePlanner.ApiService.Resources;
using AgilePlanner.Dtos.Plugins;
using AutoMapper;

namespace AgilePlanner.ApiService.Profiles;

/// <summary>
/// Catalog shapes to their wire DTOs.
///
/// <para>
/// A profile rather than a hand-written method, even though there is only one mapping here, so it
/// sits where every other conversion in this codebase does. Somebody looking for "how does a
/// catalog version become the thing the browser sees" should find it by looking where mappings
/// live, not by reading a controller.
/// </para>
///
/// <para>
/// It lives in this project rather than AgilePlanner.Profiles because the source type belongs to
/// the API. Program.cs registers both assemblies for that reason.
/// </para>
/// </summary>
public class PluginCatalogProfile : Profile
{
    public PluginCatalogProfile()
    {
        // Capabilities are a nested record on the way in and flat on the wire: the browser renders
        // them as one list of chips, and a shape it has to unwrap first would earn nothing.
        CreateMap<PluginCatalogReader.CatalogVersion, PluginVersionDto>()
            .ForMember(d => d.RequiredCapabilities, o => o.MapFrom(v => v.Capabilities.Required))
            .ForMember(d => d.OptionalCapabilities, o => o.MapFrom(v => v.Capabilities.Optional))
            .ForMember(d => d.RequiresSystemActor, o => o.MapFrom(v => v.Capabilities.RequiresSystemActor))
            .ForMember(d => d.CapabilityRationale, o => o.MapFrom(v => v.Capabilities.Rationale))
            // The reason is one coded message, sent twice: English for the API's other readers, and
            // coded beside it for the web client.
            .ForMember(d => d.IncompatibleReason,
                o => o.MapFrom(v => v.IncompatibleReason == null ? null : v.IncompatibleReason.Detail))
            .ForMember(d => d.IncompatibleReasonCoded, o => o.MapFrom(v => v.IncompatibleReason));

        CreateMap<PluginCatalogReader.CatalogSource, PluginCatalogSourceDto>();

        // What the catalog says. What is installed here, and so whether an update is on offer,
        // is read from this deployment's disk and filled by the controller.
        CreateMap<PluginCatalogReader.CatalogPlugin, AvailablePluginDto>()
            .ForMember(d => d.LatestCompatibleVersion, o => o.MapFrom(p => p.LatestCompatible!.Version))
            .ForMember(d => d.Installed, o => o.Ignore())
            .ForMember(d => d.InstalledVersion, o => o.Ignore())
            .ForMember(d => d.UpdateAvailable, o => o.Ignore());
    }
}
