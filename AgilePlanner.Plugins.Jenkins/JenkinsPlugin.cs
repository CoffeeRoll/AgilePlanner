using AgilePlanner.Plugins.Jenkins.Pipelines;
using AgilePlanner.Plugins.Jenkins.Pipelines.Data;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System;

namespace AgilePlanner.Plugins.Jenkins;

/// <summary>Configuration for the Jenkins provider (section "ResourceProviders:Jenkins").</summary>
public sealed class JenkinsOptions : ProviderEndpointOptions
{
    public const string SectionName = "ResourceProviders:Jenkins";
}

/// <summary>
/// Plugin entry point: ONE plugin owns everything Jenkins-shaped — the resource provider (job/build
/// refs), the build runner, and the whole Pipelines FEATURE (its own Postgres schema, repositories,
/// services, "PL-n" resource provider, and controllers at api/v1/pipelines, api/v1/stagetemplates,
/// api/v1/resources/pipelines, discovered via application parts). Core knows none of it; the plugin
/// consumes only SDK contracts (IResourceGraph, IProjectAccess, IPluginGate).
/// </summary>
public sealed class JenkinsPlugin : IAgilePlannerPlugin
{
    public string Name => "Jenkins";

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<JenkinsOptions>(configuration.GetSection(JenkinsOptions.SectionName));
        services.AddHttpClient("resource-provider", client => client.Timeout = TimeSpan.FromSeconds(4));
        services.AddScoped<IResourceProvider, JenkinsResourceProvider>();
        // CI capability: triggering builds of linked Jenkins jobs. The trigger client is
        // COOKIE-LESS on purpose (Jenkins session cookies are carried per attempt by the
        // runner itself — crumbs are session-bound — and a shared cookie container would
        // bleed one user's session into another's request) and does NOT follow redirects:
        // HttpClient strips the Authorization header when following one, so a redirect from
        // Jenkins or the SSO gateway would silently turn an authenticated call anonymous.
        services.AddHttpClient(JenkinsPipelineRunner.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new System.Net.Http.HttpClientHandler
            {
                UseCookies = false,
                AllowAutoRedirect = false,
            });
        services.AddScoped<IPipelineRunner, JenkinsPipelineRunner>();

        // ---- the Pipelines feature (owned data + API) ----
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
