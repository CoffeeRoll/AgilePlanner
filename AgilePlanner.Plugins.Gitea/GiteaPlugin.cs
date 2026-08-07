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
public sealed class GiteaPlugin : IAgilePlannerPluginWithContext, IPluginCapabilityDeclaration
{
    public string Name => "Gitea";

    /// <summary>
    /// Creating a branch from a task links the branch back to the card, so the card shows it in its
    /// references. That link is the only core data Gitea touches — it never reads or writes the card
    /// itself, and a person is always clicking "create branch".
    /// </summary>
    public PluginCapabilityManifest Capabilities => new()
    {
        Required = [PluginCapabilities.GraphWrite],
        RequiresSystemActor = false,
        Rationale = "Links a branch it created back to the task it was created from.",
    };

    public void ConfigureServices(PluginSetupContext context)
    {
        context.Services.Configure<GiteaOptions>(context.Configuration.GetSection(GiteaOptions.SectionName));
        // Enrichment is best-effort: fail fast so attaching never hangs on a down service.
        context.Services.AddHttpClient("resource-provider", client => client.Timeout = TimeSpan.FromSeconds(4));
        context.Services.AddScoped<IResourceProvider, GiteaResourceProvider>();
        // Source-control capability: repo/branch listing + branch creation from tasks.
        context.Services.AddScoped<IRepositoryProvider, GiteaRepositoryProvider>();
        context.Services.AddPluginData<GiteaPlugin>(context.Identity);
    }

    /// <summary>Unused: the loader calls the context overload for plugins that implement it.</summary>
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration) { }
}
