using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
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
        builder.Services.AddScoped<CardRepository>();
        builder.Services.AddScoped<ProjectRepository>();
        builder.Services.AddScoped<BoardRepository>();
        builder.Services.AddScoped<ColumnRepository>();
        builder.Services.AddScoped<SwimlaneRepository>();
        builder.Services.AddScoped<UserRepository>();
        builder.Services.AddScoped<SprintRepository>();
        builder.Services.AddScoped<CommentRepository>();
        builder.Services.AddScoped<MembershipRepository>();
        builder.Services.AddScoped<CardLinkRepository>();
        builder.Services.AddScoped<LinkTypeRepository>();
        builder.Services.AddScoped<PokerVoteRepository>();
        builder.Services.AddScoped<WorkflowStateRepository>();

        // Register services with the dependency injection container.
        builder.Services.AddScoped<CardService>();
        builder.Services.AddScoped<ProjectService>();
        builder.Services.AddScoped<BoardService>();
        builder.Services.AddScoped<ColumnService>();
        builder.Services.AddScoped<SwimlaneService>();
        builder.Services.AddScoped<UserService>();
        builder.Services.AddScoped<SprintService>();
        builder.Services.AddScoped<CommentService>();
        builder.Services.AddScoped<ProjectMemberService>();
        builder.Services.AddScoped<CardLinkService>();
        builder.Services.AddScoped<LinkTypeService>();
        builder.Services.AddScoped<PokerService>();
        builder.Services.AddScoped<WorkflowService>();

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
