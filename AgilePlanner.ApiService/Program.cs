using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Resources.Providers;
using AgilePlanner.ApiService.Services;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.PluginSdk;
using AgilePlanner.DataAccess.PlannerContext.Data;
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
        builder.Services.AddAuthentication()
            .AddKeycloakJwtBearer(
                serviceName: "keycloak",
                realm: "agileplanner",
                options =>
                {
                    options.Audience = "account";

                    // For development only - disable HTTPS metadata validation
                    // In production, use explicit Authority configuration instead
                    if (builder.Environment.IsDevelopment())
                    {
                        options.RequireHttpsMetadata = false;
                    }
                });

        // Add authorization services to the container.
        builder.Services.AddAuthorization();

        // Allow the React SPA (a separate origin) to call the API. The API authenticates via
        // bearer tokens (not cookies), so a permissive origin policy is safe for development.
        const string SpaCorsPolicy = "spa";
        builder.Services.AddCors(options =>
        {
            options.AddPolicy(SpaCorsPolicy, policy =>
                policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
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
        builder.Services.AddScoped<IWorkflowStateRepository, WorkflowStateRepository>();
        builder.Services.AddScoped<ICardTypeDefinitionRepository, CardTypeDefinitionRepository>();

        // Register services with the dependency injection container.
        builder.Services.AddScoped<ProjectGraphCache>();
        builder.Services.AddScoped<ICardService, CardService>();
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
        builder.Services.AddScoped<IResourceRepository, ResourceRepository>();
        // One ResourceService instance serves both the core-facing IResourceService and the
        // SDK-facing IResourceGraph (the subject-agnostic surface feature plugins consume).
        builder.Services.AddScoped<ResourceService>();
        builder.Services.AddScoped<IResourceService>(sp => sp.GetRequiredService<ResourceService>());
        // IResourceGraph is now what IPluginData's Graph area calls THROUGH, after authorizing.
        // Still injectable directly for out-of-tree plugins mid-migration - see its [Obsolete].
#pragma warning disable CS0618
        builder.Services.AddScoped<IResourceGraph>(sp => sp.GetRequiredService<ResourceService>());
#pragma warning restore CS0618
        // Host-context contracts for plugin controllers (membership gates + plugin-gate view),
        // plus the narrow work-item seams feature plugins use to reference core data.
        builder.Services.AddScoped<IProjectAccess, ProjectAccessAdapter>();
        builder.Services.AddScoped<IPluginGate, PluginGateAdapter>();
        builder.Services.AddScoped<IUserDirectory, UserDirectoryAdapter>();
        // Superseded by IPluginData (Specs/PluginDataAccess.md) and unused in-tree. Still registered
        // so an out-of-tree plugin built against them keeps working while it migrates.
#pragma warning disable CS0618
        builder.Services.AddScoped<IWorkItemAccess, WorkItemAccessAdapter>();
        builder.Services.AddScoped<IEstimateWriter, EstimateWriterAdapter>();
#pragma warning restore CS0618
        // Authorized plugin data access (Specs/PluginDataAccess.md). Every plugin data operation
        // funnels through PluginAuthorizer - the single implementation of the enforcement rule.
        builder.Services.AddScoped<IPluginEnablement, PluginEnablementAdapter>();
        // Installing plugins from a feed (Specs/FrontendPlugins.md phase 5). Its own client so a
        // slow or unreachable feed cannot exhaust the pool the providers share.
        builder.Services.AddHttpClient("plugin-installer", c => c.Timeout = TimeSpan.FromSeconds(60));
        builder.Services.AddScoped<PluginInstaller>();
        builder.Services.AddScoped<PluginCatalogReader>();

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

        // Configure the HTTP request pipeline.
        app.UseExceptionHandler();

        if (app.Environment.IsDevelopment())
        {
            // Enable OpenAPI and Swagger UI in development environment.
            app.MapOpenApi();
            app.UseSwaggerUI(options =>
            {
                options.SwaggerEndpoint("/openapi/v1.json", "v1");
                options.OAuthAppName("AgilePlanner API Service - Swagger UI");
                options.OAuthUsePkce();
            });
        }

        app.MapDefaultEndpoints();

        app.UseCors(SpaCorsPolicy);

        // Enable authentication and authorization middleware.
        app.UseAuthentication();
        app.UseAuthorization();

        // Attribute every write to the caller. After authentication (the principal must exist) and
        // before anything that writes, so the audit trail never has to be remembered per endpoint.
        app.UseAuditAttribution();

        // Map controller routes.
        app.MapControllers();

        app.Run();
    }
}
