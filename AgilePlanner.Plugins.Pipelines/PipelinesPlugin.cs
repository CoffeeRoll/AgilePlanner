using AgilePlanner.Plugins.Pipelines.Data;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AgilePlanner.Plugins.Pipelines;

/// <summary>
/// The whole Pipelines feature as a plugin (Specs/PluginArchitecture.md): its own Postgres schema
/// (auto-derived, self-migrated), repositories, services, the pipeline resource provider, and its
/// controllers (api/v1/pipelines, api/v1/stagetemplates, api/v1/resources/pipelines — discovered
/// via MVC application parts). Core has no compile-time knowledge of pipelines; everything the
/// plugin needs from the host arrives through SDK contracts (IResourceGraph, IProjectAccess,
/// IPluginGate, IPipelineRunner).
/// </summary>
public sealed class PipelinesPlugin : IAgilePlannerPlugin
{
    public string Name => "Pipelines";

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        // Auto-derived schema + self-migration (advisory lock + readiness + fail-safe).
        services.AddPluginDbContext<PipelinesDbContext>();

        services.AddScoped<IPipelineRepository, PipelineRepository>();
        services.AddScoped<IStageTemplateRepository, StageTemplateRepository>();
        services.AddScoped<IPipelineService, PipelineService>();
        services.AddScoped<IStageTemplateService, StageTemplateService>();

        // "PL-3" refs resolve/search through the shared graph like any provider.
        services.AddScoped<IResourceProvider, PipelineResourceProvider>();
    }
}
