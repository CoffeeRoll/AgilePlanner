using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.IdentityProvisioner;

var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();

// Database context (used to seed the application user row that mirrors the Keycloak user).
builder.AddNpgsqlDbContext<ApplicationDbContext>("postgresdb");

// Bind Keycloak provisioning options from configuration / environment.
builder.Services.Configure<KeycloakOptions>(
    builder.Configuration.GetSection(KeycloakOptions.SectionName));

// Keycloak base URL is resolved via Aspire service discovery ("http://keycloak").
var keycloakBaseUrl = builder.Configuration["Keycloak:BaseUrl"] ?? "http://keycloak";

builder.Services.AddHttpClient<KeycloakAdminClient>(client =>
{
    client.BaseAddress = new Uri(keycloakBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(30);
});

builder.Services.AddHostedService<ProvisionerWorker>();

var host = builder.Build();
host.Run();
