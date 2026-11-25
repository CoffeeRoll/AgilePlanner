using AgilePlanner.ApiService.LiveNotices;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Resources.Providers;
using AgilePlanner.ApiService.Services;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.ApiService.Services.Search;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System;

namespace AgilePlanner.ApiService;

/// <summary>
/// What core registers with the container, one method per area. <c>Program</c> calls each once.
/// </summary>
/// <remarks>
/// A service added to a constructor and to none of these fails the first request that needs it,
/// not startup. <c>ServiceRegistrationTests</c> builds the container these methods fill, and
/// fails on a dependency nothing registered.
/// </remarks>
internal static class ServiceRegistration
{
    /// <summary>
    /// One repository per aggregate the planner stores.
    /// </summary>
    public static IServiceCollection AddRepositories(this IServiceCollection services)
    {
        services.AddScoped<ICardRepository, CardRepository>();
        services.AddScoped<PlannerTransaction>();
        services.AddScoped<Repositories.AuditReader>();
        services.AddScoped<IProjectRepository, ProjectRepository>();
        services.AddScoped<IBoardRepository, BoardRepository>();
        services.AddScoped<IColumnRepository, ColumnRepository>();
        services.AddScoped<ISwimlaneRepository, SwimlaneRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ISprintRepository, SprintRepository>();
        services.AddScoped<ISprintScopeEventRepository, SprintScopeEventRepository>();
        services.AddScoped<ICommentRepository, CommentRepository>();
        services.AddScoped<IMembershipRepository, MembershipRepository>();
        services.AddScoped<IProjectFavoriteRepository, ProjectFavoriteRepository>();
        services.AddScoped<ICardLinkRepository, CardLinkRepository>();
        services.AddScoped<ILinkTypeRepository, LinkTypeRepository>();
        services.AddScoped<IBannerRepository, BannerRepository>();
        services.AddScoped<IUserSettingRepository, UserSettingRepository>();
        services.AddScoped<IWorkflowStateRepository, WorkflowStateRepository>();
        services.AddScoped<ICardTypeDefinitionRepository, CardTypeDefinitionRepository>();
        return services;
    }

    /// <summary>
    /// Cards, projects, boards, sprints and what hangs off them.
    /// </summary>
    public static IServiceCollection AddPlanningServices(this IServiceCollection services)
    {
        services.AddScoped<ProjectGraphCache>();
        services.AddScoped<ICardService, CardService>();
        services.AddScoped<CardChanges>();
        services.AddScoped<ICardTypeCatalog, CardTypeCatalog>();
        services.AddScoped<IProjectService, ProjectService>();
        services.AddScoped<IProgramService, ProgramService>();
        services.AddScoped<IBoardService, BoardService>();
        services.AddScoped<IColumnService, ColumnService>();
        services.AddScoped<ISwimlaneService, SwimlaneService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<ISprintService, SprintService>();
        services.AddScoped<ICommentService, CommentService>();
        services.AddScoped<IProjectMemberService, ProjectMemberService>();
        services.AddScoped<ICardLinkService, CardLinkService>();
        services.AddScoped<ILinkTypeService, LinkTypeService>();
        services.AddScoped<IBannerService, BannerService>();
        services.AddScoped<IUserPreferencesService, UserPreferencesService>();
        services.AddScoped<Resources.PartnerAppsStore>();
        services.AddScoped<IWorkflowService, WorkflowService>();
        return services;
    }

    /// <summary>
    /// The card search: the filter model, its resolver, and value suggestions.
    /// </summary>
    public static IServiceCollection AddSearch(this IServiceCollection services)
    {
        services.AddScoped<SearchFilterResolver>();
        services.AddScoped<ICardSearchService, CardSearchService>();
        services.AddScoped<SearchValueSuggester>();
        services.AddSingleton<PluginSearchFields>();
        return services;
    }

    /// <summary>
    /// Task import and export (Specs/ImportExport.md).
    /// </summary>
    public static IServiceCollection AddImportExport(this IServiceCollection services)
    {
        // Task import/export (Specs/ImportExport.md). PluginStateCatalog is shared by both ends:
        // it decides whose data travels and what a project may store when it comes back.
        services.AddScoped<PluginStateCatalog>();
        services.AddScoped<ITaskExportService, TaskExportService>();
        services.AddScoped<ITaskImportService, TaskImportService>();
        return services;
    }

    /// <summary>
    /// Requirements, test plans, test runs and step templates.
    /// </summary>
    public static IServiceCollection AddDocuments(this IServiceCollection services)
    {
        // Requirements editor (requirement documents are reference-graph nodes).
        services.AddScoped<IRequirementRepository, RequirementRepository>();
        services.AddScoped<IRequirementService, RequirementService>();
        // Test plan editor (test plan documents are reference-graph nodes too).
        services.AddScoped<ITestPlanRepository, TestPlanRepository>();
        services.AddScoped<ITestPlanService, TestPlanService>();
        services.AddScoped<ITestRunRepository, TestRunRepository>();
        services.AddScoped<ITestRunService, TestRunService>();
        services.AddScoped<ITestStepTemplateRepository, TestStepTemplateRepository>();
        services.AddScoped<ITestStepTemplateService, TestStepTemplateService>();
        return services;
    }

    /// <summary>
    /// The reference graph and the providers for core's own entities.
    /// </summary>
    public static IServiceCollection AddResourceGraph(this IServiceCollection services)
    {
        // ---- Reference graph + resource provider plugins ----
        // The BUILT-IN providers cover the app's own entities; external integrations (and
        // anything third-party) are PLUGIN ASSEMBLIES loaded dynamically from
        // the plugins directory below. See PLUGINS.md.
        services.AddScoped<IResourceProvider, CardResourceProvider>();
        services.AddScoped<IResourceProvider, RequirementResourceProvider>();
        services.AddScoped<IResourceProvider, TestPlanResourceProvider>();
        services.AddScoped<IResourceProvider, TestRunResourceProvider>();
        services.AddScoped<IResourceProvider, WebLinkResourceProvider>();
        services.AddScoped<ResourceProviderRegistry>();
        services.AddScoped<IResourceRepository, ResourceRepository>();
        // One ResourceService instance serves both the core-facing IResourceService and the
        // SDK-facing IResourceGraph (the subject-agnostic surface feature plugins consume).
        services.AddScoped<ResourceService>();
        services.AddScoped<IResourceService>(sp => sp.GetRequiredService<ResourceService>());
        // IResourceGraph is what IPluginData's Graph area calls THROUGH, after authorizing. Still
        // injectable directly for out-of-tree plugins not yet on IPluginData - see its [Obsolete].
#pragma warning disable CS0618
        services.AddScoped<IResourceGraph>(sp => sp.GetRequiredService<ResourceService>());
#pragma warning restore CS0618
        return services;
    }

    /// <summary>
    /// What a loaded plugin is given: gates, events, settings, grants and authorized data.
    /// </summary>
    public static IServiceCollection AddPluginHost(this IServiceCollection services)
    {
        services.AddScoped<PluginGate>();
        // Raises IEntityLifecycleHook events. Registered even with no hooks present: services
        // depend on it unconditionally, and an empty hook list makes RaiseAsync a no-op.
        services.AddScoped<EntityLifecycle>();
        // Host-context contracts for plugin controllers (membership gates + plugin-gate view),
        // plus the display-identity lookup a plugin UI needs to name the authors of its own rows.
        services.AddScoped<IProjectAccess, ProjectAccessAdapter>();
        services.AddScoped<IPluginGate, PluginGateAdapter>();
        services.AddScoped<IUserDirectory, UserDirectoryAdapter>();
        // Authorized plugin data access (Specs/PluginDataAccess.md). Every plugin data operation
        // funnels through PluginAuthorizer - the single implementation of the enforcement rule.
        services.AddScoped<IPluginEnablement, PluginEnablementAdapter>();
        // Installing plugins from a feed (Specs/FrontendPlugins.md phase 5). Its own client so a
        // slow or unreachable feed cannot exhaust the pool the providers share.
        services.AddHttpClient("plugin-installer", c => c.Timeout = TimeSpan.FromSeconds(60));
        services.AddScoped<PluginInstaller>();
        services.AddScoped<PluginCatalogReader>();

        // Plugin settings (Specs/FrontendPlugins.md). Scoped, not singleton: resolution reads the
        // database, and a value changed in the UI has to apply on the next request - which is the
        // entire reason these exist rather than IOptions<T>.
        services.AddScoped<PluginSettingsStore>();
        services.AddScoped<IPluginSettingsFactory, PluginSettingsFactory>();
        services.AddScoped<PluginGrantStore>();
        services.AddScoped<IPluginGrantStore>(sp => sp.GetRequiredService<PluginGrantStore>());
        services.AddScoped<PluginAuthorizer>();
        services.AddScoped<OwningProjectResolver>();
        services.AddScoped<PluginDataDependencies>();
        services.AddScoped<IPluginDataFactory, PluginDataFactory>();
        // Lets lifecycle hooks and field contributors tell a plugin's write from a person's, so they
        // can decline to react to their own (Specs/PluginDataAccess.md section E).
        services.AddScoped<IChangeOrigin, ChangeOrigin>();
        return services;
    }

    /// <summary>
    /// Live updates (Specs/SSE.md): the bus notices travel on, the server-sent events hub that
    /// delivers them, and the per-request buffer that keeps a change's notices back until the
    /// change is committed.
    /// </summary>
    public static IServiceCollection AddLiveNotices(this IServiceCollection services)
    {
        // The hub is the one sink today. Another transport registers as another ILiveNoticeSink.
        services.AddSingleton<LiveNoticeHub>();
        services.AddSingleton<ILiveNoticeSink>(sp => sp.GetRequiredService<LiveNoticeHub>());
        // One replica, so notices stay in this process. Several would register a bus over a broker.
        services.AddSingleton<ILiveNoticeBus, InProcessLiveNoticeBus>();
        services.AddScoped<LiveNoticeBuffer>();
        // What a plugin's AddLiveNotices<TPlugin> resolves to bind its notices to its identity.
        services.AddScoped<ILiveNoticesFactory, LiveNoticesFactory>();
        return services;
    }

    /// <summary>
    /// The system health page's reader and its metrics client.
    /// </summary>
    public static IServiceCollection AddSystemHealth(this IServiceCollection services, IConfiguration configuration)
    {
        // System health (Specs/Telemetry.md, sequencing step 4). The metrics store is queried
        // SERVER-SIDE so it never has to be reachable from an administrator's browser.
        //
        // A SHORT timeout, on its own client. This sits behind a page somebody opens because
        // something already feels wrong, and the default 100 seconds would hang that page on
        // exactly the deployment where the monitoring is the thing that is broken.
        services.AddHttpClient(PrometheusQuery.HttpClientName, c =>
        {
            var url = configuration[SystemHealthReader.PrometheusUrlKey];
            if (!string.IsNullOrWhiteSpace(url))
            {
                c.BaseAddress = new Uri(url.TrimEnd('/') + "/");
            }
            c.Timeout = TimeSpan.FromSeconds(5);
        });
        services.AddScoped<PrometheusQuery>();
        services.AddScoped<SystemHealthReader>();
        return services;
    }
}
