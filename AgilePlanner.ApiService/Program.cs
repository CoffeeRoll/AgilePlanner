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

        // Add AutoMapper and register profiles from the Profiles assembly.
        // Using typeof(CardProfile).Assembly ensures that all profiles in the same assembly as CardProfile are registered.
        builder.Services.AddAutoMapper(typeof(CardProfile).Assembly);

        // Register repositories with the dependency injection container.
        builder.Services.AddScoped<ICardRepository, CardRepository>();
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
        builder.Services.AddScoped<IPlanningPokerVoteRepository, PokerVoteRepository>();
        builder.Services.AddScoped<IPlanningPokerSessionRepository, PlanningPokerSessionRepository>();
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
        builder.Services.AddScoped<IPlanningPokerService, PlanningPokerService>();
        builder.Services.AddScoped<IWorkflowService, WorkflowService>();

        // ---- Reference graph + resource provider plugins ----
        // The BUILT-IN providers cover the app's own entities; external integrations (Gitea,
        // Wiki.js, Jenkins, anything third-party) are PLUGIN ASSEMBLIES loaded dynamically from
        // the plugins directory below. See PLUGINS.md.
        builder.Services.AddScoped<IResourceProvider, CardResourceProvider>();
        builder.Services.AddScoped<IResourceProvider, RequirementResourceProvider>();
        builder.Services.AddScoped<IResourceProvider, TestPlanResourceProvider>();
        builder.Services.AddScoped<IResourceProvider, TestRunResourceProvider>();
        builder.Services.AddScoped<IResourceProvider, PipelineResourceProvider>();
        builder.Services.AddScoped<IResourceProvider, WebLinkResourceProvider>();
        builder.Services.AddScoped<ResourceProviderRegistry>();
        builder.Services.AddScoped<PluginGate>();
        builder.Services.AddScoped<IResourceRepository, ResourceRepository>();
        builder.Services.AddScoped<IResourceService, ResourceService>();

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

        // Pipeline editor (Jenkinsfile definitions are reference-graph nodes).
        builder.Services.AddScoped<IPipelineRepository, PipelineRepository>();
        builder.Services.AddScoped<IPipelineService, PipelineService>();
        builder.Services.AddScoped<IStageTemplateRepository, StageTemplateRepository>();
        builder.Services.AddScoped<IStageTemplateService, StageTemplateService>();

        // Add service defaults & Aspire client integrations.
        builder.AddServiceDefaults();

        // Add services to the container.
        builder.Services.AddProblemDetails();

        // Add controllers to the container.
        builder.Services.AddControllers();

        // Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
        builder.Services.AddOpenApi();

        var app = builder.Build();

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

        // Map controller routes.
        app.MapControllers();

        app.Run();
    }
}
