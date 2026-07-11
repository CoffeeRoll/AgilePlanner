using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System;

namespace AgilePlanner.Plugins.Gitea;

/// <summary>Configuration for the Gitea provider (section "ResourceProviders:Gitea").</summary>
public sealed class GiteaOptions : ProviderEndpointOptions
{
    public const string SectionName = "ResourceProviders:Gitea";

    /// <summary>Base URL CI agents use to clone (e.g. the container-network address
    /// "http://gitea.dev.internal:3000"). Gitea advertises clone URLs on its browser-facing
    /// ROOT_URL, which a CI container can't reach — when set, advertised clone URLs are
    /// rebased onto this. Null keeps them as advertised.</summary>
    public string? CloneUrlBase { get; set; }
}

/// <summary>Plugin entry point: registers the Gitea resource provider.</summary>
public sealed class GiteaPlugin : IAgilePlannerPlugin
{
    public string Name => "Gitea";

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<GiteaOptions>(configuration.GetSection(GiteaOptions.SectionName));
        // Enrichment is best-effort: fail fast so attaching never hangs on a down service.
        services.AddHttpClient("resource-provider", client => client.Timeout = TimeSpan.FromSeconds(4));
        services.AddScoped<IResourceProvider, GiteaResourceProvider>();
        // Source-control capability: repo/branch listing + branch creation from tasks.
        services.AddScoped<IRepositoryProvider, GiteaRepositoryProvider>();
    }
}
