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

/// <summary>Plugin entry point: registers the Wiki.js resource provider, which also serves as
/// the host's wiki page provisioner ("Edit on Wiki.js" in the requirements editor).</summary>
public sealed class WikiJsPlugin : IAgilePlannerPlugin
{
    public string Name => "Wiki.js";

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<WikiJsOptions>(configuration.GetSection(WikiJsOptions.SectionName));
        services.AddHttpClient("resource-provider", client => client.Timeout = TimeSpan.FromSeconds(4));
        services.AddScoped<WikiJsResourceProvider>();
        services.AddScoped<IResourceProvider>(sp => sp.GetRequiredService<WikiJsResourceProvider>());
        services.AddScoped<IWikiPageProvisioner>(sp => sp.GetRequiredService<WikiJsResourceProvider>());
    }
}
