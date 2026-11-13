using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Resources.Providers;
using AgilePlanner.ApiService.Services;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.ApiService.Services.Search;
using AgilePlanner.PluginSdk;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.ServiceDefaults;
using AgilePlanner.Profiles;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AgilePlanner.ApiService;

public partial class Program
{
    private static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // Add database context using Npgsql for PostgreSQL.
        // The connection string is expected to be defined in the configuration with the key "postgresdb".
        // This is provided automatically by the Aspire platform when the service is deployed, and should be set up in the local development environment as well.
        builder.AddNpgsqlDbContext<ApplicationDbContext>("postgresdb");

        // Add authentication services to the container and configure Keycloak JWT Bearer authentication.
        //
        // The audience is the API's OWN client, not Keycloak's built-in "account". That matters
        // because the realm also holds confidential clients for the companion services (Gitea,
        // Wiki.js, Jenkins, ArtifactKeeper): every token the realm issues carries "account", so
        // accepting it meant a token minted for any companion satisfied this check. The identity
        // provisioner puts an audience mapper on the SPA and web clients, and only those, so only
        // a token meant for this API carries this value.
        //
        // Configurable because an upgrade is ordered against us: the provisioner is a post-upgrade
        // hook, so it reconciles the mapper AFTER new API pods are already running. An operator
        // mid-transition can widen this to "agileplanner-api,account" for one release and then
        // narrow it again. The DEFAULT is the strict one.
        var audiences = (builder.Configuration["Keycloak:Audiences"] ?? IdentityDefaults.ApiAudience)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        builder.Services.AddAuthentication()
            .AddKeycloakJwtBearer(
                serviceName: "keycloak",
                realm: builder.Configuration["Keycloak:Realm"] ?? IdentityDefaults.Realm,
                options =>
                {
                    options.TokenValidationParameters.ValidateAudience = true;
                    options.TokenValidationParameters.ValidAudiences = audiences;

                    // For development only - disable HTTPS metadata validation
                    // In production, use explicit Authority configuration instead
                    if (builder.Environment.IsDevelopment())
                    {
                        options.RequireHttpsMetadata = false;
                    }
                });

        // Add authorization services to the container.
        builder.Services.AddAuthorization();

        // A ceiling on accidents and trivial abuse (Specs/CodeQualityReview.md A4).
        builder.Services.AddPlannerRateLimiting();

        // CORS is a DEVELOPMENT concern here, which is why the deployed default is to allow
        // nothing.
        //
        // In every deployed topology the SPA and the API share an origin: the SPA ships with
        // apiUrl="" and calls /api relatively, nginx reverse-proxies it inside the web container,
        // and the ingress routes Host/api to the API Service on that same host. No browser ever
        // makes a cross-origin call, so an empty allow-list breaks nothing.
        //
        // Development is different: the Vite dev server is on its own port, so it genuinely is
        // cross-origin, and its port moves around. Listing it would be a configuration step with
        // no security value on a laptop.
        //
        // Anyone hosting the SPA somewhere other than beside the API sets Cors:AllowedOrigins.
        const string SpaCorsPolicy = "spa";
        var allowedOrigins = (builder.Configuration["Cors:AllowedOrigins"] ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        builder.Services.AddCors(options =>
        {
            options.AddPolicy(SpaCorsPolicy, policy =>
            {
                if (builder.Environment.IsDevelopment())
                {
                    policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
                    return;
                }
                // WithOrigins([]) allows no origin, which is the intended deployed default.
                policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod();
            });
        });

        // Data Protection keys go in the database, not the container filesystem.
        //
        // The default writes them to ~/.aspnet/DataProtection-Keys and logs that they "may not be
        // persisted outside of the container" - true and harmless while nothing durable is
        // protected, and data loss the moment plugin secrets are (Specs/FrontendPlugins.md).
        //
        // SetApplicationName is deliberate: it is the purpose string every key derives from, so
        // leaving it to default to the entry assembly name means a rename silently orphans every
        // secret already stored.
        builder.Services.AddDataProtection()
            .SetApplicationName("AgilePlanner")
            .PersistKeysToDbContext<ApplicationDbContext>();

        // Add AutoMapper and register profiles from the Profiles assembly.
        // Using typeof(CardProfile).Assembly ensures that all profiles in the same assembly as CardProfile are registered.
        // Both assemblies: the shared profiles, plus the API's own for types that belong to it
        // (the plugin catalog shapes, which AgilePlanner.Profiles cannot see).
        builder.Services.AddAutoMapper(typeof(CardProfile).Assembly, typeof(Program).Assembly);

        // Register repositories with the dependency injection container.
        builder.Services.AddScoped<ICardRepository, CardRepository>();
        builder.Services.AddScoped<Repositories.AuditReader>();
        builder.Services.AddScoped<IProjectRepository, ProjectRepository>();
        builder.Services.AddScoped<IBoardRepository, BoardRepository>();
        builder.Services.AddScoped<IColumnRepository, ColumnRepository>();
        builder.Services.AddScoped<ISwimlaneRepository, SwimlaneRepository>();
        builder.Services.AddScoped<IUserRepository, UserRepository>();
        builder.Services.AddScoped<ISprintRepository, SprintRepository>();
        builder.Services.AddScoped<ISprintScopeEventRepository, SprintScopeEventRepository>();
        builder.Services.AddScoped<ICommentRepository, CommentRepository>();
        builder.Services.AddScoped<IMembershipRepository, MembershipRepository>();
        builder.Services.AddScoped<IProjectFavoriteRepository, ProjectFavoriteRepository>();
        builder.Services.AddScoped<ICardLinkRepository, CardLinkRepository>();
        builder.Services.AddScoped<ILinkTypeRepository, LinkTypeRepository>();
        builder.Services.AddScoped<IBannerRepository, BannerRepository>();
        builder.Services.AddScoped<IUserSettingRepository, UserSettingRepository>();
        builder.Services.AddScoped<IWorkflowStateRepository, WorkflowStateRepository>();
        builder.Services.AddScoped<ICardTypeDefinitionRepository, CardTypeDefinitionRepository>();

        // Register services with the dependency injection container.
        builder.Services.AddScoped<ProjectGraphCache>();
        builder.Services.AddScoped<ICardService, CardService>();
        builder.Services.AddScoped<SearchFilterResolver>();
        builder.Services.AddScoped<ICardSearchService, CardSearchService>();
        builder.Services.AddScoped<SearchValueSuggester>();
        builder.Services.AddSingleton<PluginSearchFields>();
        builder.Services.AddScoped<ICardTypeCatalog, CardTypeCatalog>();
        builder.Services.AddScoped<IProjectService, ProjectService>();
        builder.Services.AddScoped<IProgramService, ProgramService>();
        builder.Services.AddScoped<IBoardService, BoardService>();
        builder.Services.AddScoped<IColumnService, ColumnService>();
        builder.Services.AddScoped<ISwimlaneService, SwimlaneService>();
        builder.Services.AddScoped<IUserService, UserService>();
        builder.Services.AddScoped<ISprintService, SprintService>();
        builder.Services.AddScoped<ICommentService, CommentService>();
        builder.Services.AddScoped<IProjectMemberService, ProjectMemberService>();
        builder.Services.AddScoped<ICardLinkService, CardLinkService>();
        builder.Services.AddScoped<ILinkTypeService, LinkTypeService>();
        builder.Services.AddScoped<IBannerService, BannerService>();
        builder.Services.AddScoped<IUserPreferencesService, UserPreferencesService>();
        builder.Services.AddScoped<Resources.PartnerAppsStore>();
        builder.Services.AddScoped<IWorkflowService, WorkflowService>();

        // Task import/export (Specs/ImportExport.md). PluginStateCatalog is shared by both ends:
        // it decides whose data travels and what a project may store when it comes back.
        builder.Services.AddScoped<PluginStateCatalog>();
        builder.Services.AddScoped<ITaskExportService, TaskExportService>();
        builder.Services.AddScoped<ITaskImportService, TaskImportService>();

        // ---- Reference graph + resource provider plugins ----
        // The BUILT-IN providers cover the app's own entities; external integrations (and
        // anything third-party) are PLUGIN ASSEMBLIES loaded dynamically from
        // the plugins directory below. See PLUGINS.md.
        builder.Services.AddScoped<IResourceProvider, CardResourceProvider>();
        builder.Services.AddScoped<IResourceProvider, RequirementResourceProvider>();
        builder.Services.AddScoped<IResourceProvider, TestPlanResourceProvider>();
        builder.Services.AddScoped<IResourceProvider, TestRunResourceProvider>();
        builder.Services.AddScoped<IResourceProvider, WebLinkResourceProvider>();
        builder.Services.AddScoped<ResourceProviderRegistry>();
        builder.Services.AddScoped<PluginGate>();
        // Raises IEntityLifecycleHook events. Registered even with no hooks present: services
        // depend on it unconditionally, and an empty hook list makes RaiseAsync a no-op.
        builder.Services.AddScoped<EntityLifecycle>();
        builder.Services.AddScoped<IResourceRepository, ResourceRepository>();
        // One ResourceService instance serves both the core-facing IResourceService and the
        // SDK-facing IResourceGraph (the subject-agnostic surface feature plugins consume).
        builder.Services.AddScoped<ResourceService>();
        builder.Services.AddScoped<IResourceService>(sp => sp.GetRequiredService<ResourceService>());
        // IResourceGraph is what IPluginData's Graph area calls THROUGH, after authorizing. Still
        // injectable directly for out-of-tree plugins not yet on IPluginData - see its [Obsolete].
#pragma warning disable CS0618
        builder.Services.AddScoped<IResourceGraph>(sp => sp.GetRequiredService<ResourceService>());
#pragma warning restore CS0618
        // Host-context contracts for plugin controllers (membership gates + plugin-gate view),
        // plus the display-identity lookup a plugin UI needs to name the authors of its own rows.
        builder.Services.AddScoped<IProjectAccess, ProjectAccessAdapter>();
        builder.Services.AddScoped<IPluginGate, PluginGateAdapter>();
        builder.Services.AddScoped<IUserDirectory, UserDirectoryAdapter>();
        // Authorized plugin data access (Specs/PluginDataAccess.md). Every plugin data operation
        // funnels through PluginAuthorizer - the single implementation of the enforcement rule.
        builder.Services.AddScoped<IPluginEnablement, PluginEnablementAdapter>();
        // Installing plugins from a feed (Specs/FrontendPlugins.md phase 5). Its own client so a
        // slow or unreachable feed cannot exhaust the pool the providers share.
        builder.Services.AddHttpClient("plugin-installer", c => c.Timeout = TimeSpan.FromSeconds(60));
        builder.Services.AddScoped<PluginInstaller>();
        builder.Services.AddScoped<PluginCatalogReader>();

        // System health (Specs/Telemetry.md, sequencing step 4). The metrics store is queried
        // SERVER-SIDE so it never has to be reachable from an administrator's browser.
        //
        // A SHORT timeout, on its own client. This sits behind a page somebody opens because
        // something already feels wrong, and the default 100 seconds would hang that page on
        // exactly the deployment where the monitoring is the thing that is broken.
        builder.Services.AddHttpClient(PrometheusQuery.HttpClientName, c =>
        {
            var url = builder.Configuration[SystemHealthReader.PrometheusUrlKey];
            if (!string.IsNullOrWhiteSpace(url))
            {
                c.BaseAddress = new Uri(url.TrimEnd('/') + "/");
            }
            c.Timeout = TimeSpan.FromSeconds(5);
        });
        builder.Services.AddScoped<PrometheusQuery>();
        builder.Services.AddScoped<SystemHealthReader>();

        // Plugin settings (Specs/FrontendPlugins.md). Scoped, not singleton: resolution reads the
        // database, and a value changed in the UI has to apply on the next request - which is the
        // entire reason these exist rather than IOptions<T>.
        builder.Services.AddScoped<PluginSettingsStore>();
        builder.Services.AddScoped<IPluginSettingsFactory, PluginSettingsFactory>();
        builder.Services.AddScoped<PluginGrantStore>();
        builder.Services.AddScoped<IPluginGrantStore>(sp => sp.GetRequiredService<PluginGrantStore>());
        builder.Services.AddScoped<PluginAuthorizer>();
        builder.Services.AddScoped<OwningProjectResolver>();
        builder.Services.AddScoped<PluginDataDependencies>();
        builder.Services.AddScoped<IPluginDataFactory, PluginDataFactory>();
        // Lets lifecycle hooks and field contributors tell a plugin's write from a person's, so they
        // can decline to react to their own (Specs/PluginDataAccess.md section E).
        builder.Services.AddScoped<IChangeOrigin, ChangeOrigin>();

        // Dynamically load plugin assemblies (each registers its own providers/services).
        PluginLoader.LoadPlugins(builder);

        // Requirements editor (requirement documents are reference-graph nodes).
        builder.Services.AddScoped<IRequirementRepository, RequirementRepository>();
        builder.Services.AddScoped<IRequirementService, RequirementService>();
        // Test plan editor (test plan documents are reference-graph nodes too).
        builder.Services.AddScoped<ITestPlanRepository, TestPlanRepository>();
        builder.Services.AddScoped<ITestPlanService, TestPlanService>();
        builder.Services.AddScoped<ITestRunRepository, TestRunRepository>();
        builder.Services.AddScoped<ITestRunService, TestRunService>();
        builder.Services.AddScoped<ITestStepTemplateRepository, TestStepTemplateRepository>();
        builder.Services.AddScoped<ITestStepTemplateService, TestStepTemplateService>();

        // NOTE: whole features can live in FEATURE PLUGINS (see Specs/PluginArchitecture.md): their
        // repositories, services, controllers, resource providers, and database schemas live in the
        // plugin assembly and register themselves - nothing to wire here.

        // Add service defaults & Aspire client integrations.
        builder.AddServiceDefaults();

        // Readiness means "can serve a request", and for this API that means the database.
        //
        // AddServiceDefaults registers a "self" check only, so without this /health and /alive
        // would answer identically and readiness would be decorative - the pod would stay in the
        // Service while every request failed (Specs/Telemetry.md section 6).
        //
        // Deliberately NOT tagged "live". Liveness excludes dependencies: a pod restarted because
        // its database blinked is a crash loop replacing an instance that would have recovered.
        builder.Services.AddHealthChecks()
            .AddDbContextCheck<ApplicationDbContext>("database", tags: ["ready"]);

        // Add services to the container.
        builder.Services.AddProblemDetails();

        // Add controllers to the container - INCLUDING controllers contributed by plugins. Plugin
        // assemblies load in their own AssemblyLoadContext (see PluginLoader) and aren't auto-
        // discovered by MVC, so register each loaded plugin assembly as an application part. This is
        // a generic, one-time seam: any plugin that ships controllers is picked up with no core edit.
        // A plugin that can't contribute a part is logged and skipped - one bad plugin never breaks
        // the host (matching the loader's own contract).
        var mvcBuilder = builder.Services.AddControllers(options =>
        {
            // A plugin refusal is a 403 (or a 429), not a 500. Registered here rather than per
            // controller because plugin controllers arrive as application parts below - anything
            // they have to opt into is something one of them will miss.
            options.Filters.Add<PluginExceptionFilter>();

            // A rule a service throws on is the same coded 400 an action returns with
            // Invalid(ApiError), so no controller has to catch it to say so.
            options.Filters.Add<ApiErrorExceptionFilter>();
        });
        foreach (var plugin in Resources.PluginCatalog.Plugins)
        {
            try
            {
                mvcBuilder.PartManager.ApplicationParts.Add(
                    new Microsoft.AspNetCore.Mvc.ApplicationParts.AssemblyPart(plugin.Assembly));
            }
            catch (System.Exception ex)
            {
                System.Console.Error.WriteLine(
                    $"[plugins] Could not add controllers from '{plugin.Name}': {ex.Message}");
            }
        }

        // Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
        builder.Services.AddOpenApi();

        var app = builder.Build();

        // Plugin directories nothing points at - a version that was replaced, one an uninstall
        // unreferenced, one left by an interrupted install. Nothing is loaded from them and nothing
        // holds them at this moment, so this is when they can go (Specs/PluginActivation.md).
        using (var startup = app.Services.CreateScope())
        {
            startup.ServiceProvider.GetRequiredService<PluginInstaller>().CollectGarbage();
        }

        // Read the plugins' card fields now, so that one a search cannot name is reported at startup
        // rather than at the first search.
        app.Services.GetRequiredService<PluginSearchFields>();

        // Configure the HTTP request pipeline.
        app.UseExceptionHandler();

        // OpenAPI and Swagger UI in EVERY environment, not just development
        // (Specs/CodeQualityReview.md B4).
        //
        // Without it, a deployed instance exposes no machine-readable contract at all, and an
        // integrator's only options are reading the TypeScript client or the controllers. What is
        // published here is a description of endpoints that are already authenticated: it lists
        // routes and shapes, not data, and every one of them still refuses an unauthorized caller.
        // Withholding it protects nothing and costs the first afternoon of anyone building against
        // this.
        //
        // The UI is served too, deliberately. It is how someone evaluates the API without writing
        // a client first, and how a team builds small internal tools against it.
        app.MapOpenApi();
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint("/openapi/v1.json", "v1");
            options.OAuthAppName("AgilePlanner API Service - Swagger UI");
            options.OAuthUsePkce();
        });

        app.MapDefaultEndpoints();

        app.UseCors(SpaCorsPolicy);

        // Enable authentication and authorization middleware.
        app.UseAuthentication();
        app.UseAuthorization();

        // After authentication on purpose: limits are keyed on the signed-in user where there is
        // one, so that everyone behind a single office NAT is not sharing one bucket.
        app.UseRateLimiter();

        // Attribute every write to the caller. After authentication (the principal must exist) and
        // before anything that writes, so the audit trail never has to be remembered per endpoint.
        app.UseAuditAttribution();

        // Map controller routes.
        app.MapControllers();

        app.Run();
    }
}
