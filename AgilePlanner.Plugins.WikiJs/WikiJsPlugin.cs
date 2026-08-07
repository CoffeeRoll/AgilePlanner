using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System;

namespace AgilePlanner.Plugins.WikiJs;

/// <summary>Configuration for the Wiki.js provider (section "ResourceProviders:WikiJs").</summary>
public sealed class WikiJsOptions : ProviderEndpointOptions
{
    public const string SectionName = "ResourceProviders:WikiJs";
}

/// <summary>Plugin entry point: ONE plugin owns everything Wiki.js-shaped — the resource provider
/// (page refs + live content) AND the "Edit on Wiki.js" page-provisioning flow, served by this
/// plugin's own controller (api/v1/wikijs, discovered via application parts). Core knows none of
/// it; the plugin consumes only SDK contracts (IPluginData, IProjectAccess, IPluginGate).</summary>
public sealed class WikiJsPlugin : IAgilePlannerPluginWithContext, IPluginCapabilityDeclaration
{
    public string Name => "Wiki.js";

    /// <summary>
    /// Publishing a requirement page reads the graph to check the requirement exists, then links the
    /// wiki page back to it. It never touches work items, and there is always a person clicking
    /// "Edit on Wiki.js", so it never acts without a user.
    /// </summary>
    public PluginCapabilityManifest Capabilities => new()
    {
        Required = [PluginCapabilities.GraphRead, PluginCapabilities.GraphWrite],
        RequiresSystemActor = false,
        Rationale = "Checks the requirement exists, then links its wiki page back to it.",
    };

    public void ConfigureServices(PluginSetupContext context)
    {
        context.Services.Configure<WikiJsOptions>(
            context.Configuration.GetSection(WikiJsOptions.SectionName));
        context.Services.AddHttpClient("resource-provider", client => client.Timeout = TimeSpan.FromSeconds(4));
        context.Services.AddScoped<WikiJsResourceProvider>();
        context.Services.AddScoped<IResourceProvider>(sp => sp.GetRequiredService<WikiJsResourceProvider>());
        context.Services.AddPluginData<WikiJsPlugin>(context.Identity);
    }

    /// <summary>Unused: the loader calls the context overload for plugins that implement it.</summary>
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration) { }
}
