using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System;

namespace AgilePlanner.Plugins.Mattermost;

/// <summary>Configuration for the Mattermost plugin (section "ResourceProviders:Mattermost").</summary>
public sealed class MattermostOptions
{
    public const string SectionName = "ResourceProviders:Mattermost";

    /// <summary>Browser-facing base URL of Mattermost (also used for the REST calls — the API
    /// service runs on the host, so the public address is reachable). Empty disables the plugin.</summary>
    public string? BaseUrl { get; set; }

    /// <summary>Local (email/password) service account used for user lookups. The companion
    /// container's bootstrap script creates it; see AgilePlanner.Plugins.Mattermost/bootstrap.sh.</summary>
    public string? ServiceUsername { get; set; }

    public string? ServicePassword { get; set; }

    /// <summary>Team name (slug) deep links open conversations in ("agileplanner").</summary>
    public string TeamName { get; set; } = "agileplanner";
}

/// <summary>Plugin entry point: registers the Mattermost member-contact provider.</summary>
public sealed class MattermostPlugin : IAgilePlannerPlugin
{
    public string Name => "Mattermost";

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<MattermostOptions>(configuration.GetSection(MattermostOptions.SectionName));
        // Lookups are best-effort page decoration: fail fast so the Team page never hangs on
        // a down chat service.
        services.AddHttpClient("mattermost-contacts", client => client.Timeout = TimeSpan.FromSeconds(4));
        services.AddScoped<IMemberContactProvider, MattermostContactProvider>();
    }
}
