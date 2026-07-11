using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AgilePlanner.IdentityProvisioner;

/// <summary>
/// Runs once at startup: provisions the Keycloak realm/client/role/default user,
/// seeds a matching application user row, then exits so dependents can continue.
/// </summary>
public sealed class ProvisionerWorker(
    IServiceProvider _serviceProvider,
    IHostApplicationLifetime _lifetime,
    IOptions<KeycloakOptions> _options,
    ILogger<ProvisionerWorker> _logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var options = _options.Value;

        try
        {
            using var scope = _serviceProvider.CreateScope();
            var keycloak = scope.ServiceProvider.GetRequiredService<KeycloakAdminClient>();

            _logger.LogInformation("Starting Keycloak provisioning for realm '{Realm}'.", options.Realm);

            await keycloak.AuthenticateAsync(options.AdminUsername, options.AdminPassword, stoppingToken);
            await keycloak.EnsureRealmAsync(options.Realm, stoppingToken);

            var scopeId = await keycloak.EnsureClientScopeAsync(options.Realm, options.WebScope, stoppingToken);
            await keycloak.EnsureWebClientAsync(
                options.Realm, options.WebClientId, scopeId, options.WebScope, options.ApiAudience, stoppingToken);

            // Public PKCE client for the React SPA (same scope + API audience mapper).
            await keycloak.EnsureWebClientAsync(
                options.Realm, options.SpaClientId, scopeId, options.WebScope, options.ApiAudience, stoppingToken);

            // Confidential clients for the companion services. They share the realm, so every
            // realm user can sign in to Gitea and Wiki.js through Keycloak.
            await keycloak.EnsureConfidentialClientAsync(
                options.Realm, options.GiteaClientId, options.GiteaClientSecret, stoppingToken);
            await keycloak.EnsureConfidentialClientAsync(
                options.Realm, options.WikiClientId, options.WikiClientSecret, stoppingToken);
            await keycloak.EnsureConfidentialClientAsync(
                options.Realm, options.JenkinsClientId, options.JenkinsClientSecret, stoppingToken);

            var adminRole = await keycloak.EnsureRealmRoleAsync(options.Realm, "admin", stoppingToken);

            // Admin user (gets the realm "admin" role).
            var adminId = await keycloak.EnsureUserAsync(options.DefaultUser, options.Realm, stoppingToken);
            await keycloak.AssignRealmRoleAsync(options.Realm, adminId, adminRole, stoppingToken);
            await SeedApplicationUserAsync(scope.ServiceProvider, adminId, options.DefaultUser, stoppingToken);

            // Non-admin member users for testing the normal and multi-user workflows. No admin
            // role, no project memberships — a project admin must add them before they can
            // access anything.
            foreach (var memberUser in options.MemberUsers)
            {
                var memberId = await keycloak.EnsureUserAsync(memberUser, options.Realm, stoppingToken);
                await SeedApplicationUserAsync(scope.ServiceProvider, memberId, memberUser, stoppingToken);
            }

            _logger.LogInformation("Keycloak provisioning completed successfully.");
            Environment.ExitCode = 0;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Keycloak provisioning failed.");
            Environment.ExitCode = 1;
        }
        finally
        {
            _lifetime.StopApplication();
        }
    }

    private async Task SeedApplicationUserAsync(
        IServiceProvider services, string identityProviderId, DefaultUserOptions user, CancellationToken ct)
    {
        var dbContext = services.GetRequiredService<ApplicationDbContext>();

        var exists = await dbContext.Users
            .AnyAsync(u => u.IdentityProviderId == identityProviderId, ct);

        if (exists)
        {
            _logger.LogInformation("Application user for '{Username}' already seeded.", user.Username);
            return;
        }

        dbContext.Users.Add(new User
        {
            Id = Guid.NewGuid(),
            IdentityProviderId = identityProviderId,
            Username = user.Username,
            Email = user.Email,
            FirstName = user.FirstName,
            LastName = user.LastName
        });

        await dbContext.SaveChangesAsync(ct);
        _logger.LogInformation("Seeded application user for '{Username}'.", user.Username);
    }
}
