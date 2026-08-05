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
/// it; the plugin consumes only SDK contracts (IResourceGraph, IProjectAccess, IPluginGate).</summary>
public sealed class WikiJsPlugin : IAgilePlannerPlugin
{
    public string Name => "Wiki.js";

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<WikiJsOptions>(configuration.GetSection(WikiJsOptions.SectionName));
        services.AddHttpClient("resource-provider", client => client.Timeout = TimeSpan.FromSeconds(4));
        services.AddScoped<WikiJsResourceProvider>();
        services.AddScoped<IResourceProvider>(sp => sp.GetRequiredService<WikiJsResourceProvider>());
    }
}
