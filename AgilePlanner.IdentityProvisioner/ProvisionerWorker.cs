using System.Globalization;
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
            // Permit custom user attributes (needed for Mattermost's per-user "mattermost_id").
            await keycloak.EnsureUnmanagedUserAttributesAsync(options.Realm, stoppingToken);

            var scopeId = await keycloak.EnsureClientScopeAsync(options.Realm, options.WebScope, stoppingToken);
            await keycloak.EnsureWebClientAsync(
                options.Realm, options.WebClientId, scopeId, options.WebScope, options.ApiAudience, stoppingToken);

            // Public PKCE client for the React SPA (same scope + API audience mapper).
            await keycloak.EnsureWebClientAsync(
                options.Realm, options.SpaClientId, scopeId, options.WebScope, options.ApiAudience, stoppingToken);

            // Confidential clients for the companion services. They share the realm, so every
            // realm user can sign in to Gitea and Wiki.js through Keycloak.
            // Gitea's client carries a nickname mapper; see KeycloakAdminClient.GiteaClientMappers.
            await keycloak.EnsureConfidentialClientAsync(
                options.Realm, options.GiteaClientId, options.GiteaClientSecret, stoppingToken,
                KeycloakAdminClient.GiteaClientMappers());
            await keycloak.EnsureConfidentialClientAsync(
                options.Realm, options.WikiClientId, options.WikiClientSecret, stoppingToken);
            await keycloak.EnsureConfidentialClientAsync(
                options.Realm, options.JenkinsClientId, options.JenkinsClientSecret, stoppingToken);
            // Mattermost's SSO client carries extra user-API mappers (see the method).
            await keycloak.EnsureMattermostClientAsync(
                options.Realm, options.MattermostClientId, options.MattermostClientSecret, stoppingToken);

            var adminRole = await keycloak.EnsureRealmRoleAsync(options.Realm, "admin", stoppingToken);

            // Admin user (gets the realm "admin" role).
            var adminId = await keycloak.EnsureUserAsync(options.DefaultUser, options.Realm, stoppingToken);
            await keycloak.AssignRealmRoleAsync(options.Realm, adminId, adminRole, stoppingToken);
            await keycloak.EnsureUserAttributeAsync(
                options.Realm, adminId, "mattermost_id", MattermostId(options.DefaultUser.Username), stoppingToken);
            await keycloak.EnsureUserAttributeAsync(
                options.Realm, adminId, "mattermost_username", MattermostUsername(options.DefaultUser.Username), stoppingToken);
            await keycloak.EnsureUserAttributeAsync(
                options.Realm, adminId, "gitea_username", GiteaUsername(options.DefaultUser.Username), stoppingToken);
            await SeedApplicationUserAsync(scope.ServiceProvider, adminId, options.DefaultUser, stoppingToken);

            // Non-admin member users for testing the normal and multi-user workflows. No admin
            // role, no project memberships - a project admin must add them before they can
            // access anything. Opt-in: their passwords are literals in KeycloakOptions.
            if (!options.SeedMemberUsers)
            {
                _logger.LogInformation(
                    "Skipping the seeded member users; set Keycloak:SeedMemberUsers to add them.");
            }
            foreach (var memberUser in options.SeedMemberUsers ? options.MemberUsers : [])
            {
                var memberId = await keycloak.EnsureUserAsync(memberUser, options.Realm, stoppingToken);
                await keycloak.EnsureUserAttributeAsync(
                    options.Realm, memberId, "mattermost_id", MattermostId(memberUser.Username), stoppingToken);
                await keycloak.EnsureUserAttributeAsync(
                    options.Realm, memberId, "mattermost_username", MattermostUsername(memberUser.Username), stoppingToken);
                await keycloak.EnsureUserAttributeAsync(
                    options.Realm, memberId, "gitea_username", GiteaUsername(memberUser.Username), stoppingToken);
                await SeedApplicationUserAsync(scope.ServiceProvider, memberId, memberUser, stoppingToken);
            }

            await BackfillCompanionAttributesAsync(keycloak, options.Realm, stoppingToken);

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

    /// <summary>
    /// Gives every user in the realm the per-user attributes the companion SSO clients map into
    /// claims, not just the ones this provisioner created.
    /// <para>
    /// Mattermost Team Edition's only SSO is its GitLab provider, which requires a NUMERIC id
    /// plus username and login in the OAuth user object. Keycloak's subject is a UUID and it
    /// has no numeric per-user identifier, so those claims can only come from attributes this
    /// provisioner computes - which means a user added directly in Keycloak has none of them,
    /// authenticates successfully, and is then rejected by Mattermost with "Could not parse
    /// auth data out of gitlab user object". The realm is the user directory, so anyone in it
    /// needs to work, not only the accounts that happened to be seeded.
    /// </para>
    /// <para>
    /// Idempotent: <see cref="KeycloakAdminClient.EnsureUserAttributeAsync"/> leaves an existing
    /// value alone, so a username Mattermost has already recorded never moves underneath it.
    /// Re-running the provisioner is what picks up users added since the last run.
    /// </para>
    /// </summary>
    private async Task BackfillCompanionAttributesAsync(
        KeycloakAdminClient keycloak, string realm, CancellationToken ct)
    {
        var users = await keycloak.ListUsersAsync(realm, ct);
        var filled = 0;
        foreach (var (id, username) in users)
        {
            if (await keycloak.EnsureUserAttributeAsync(realm, id, "mattermost_id", MattermostId(username), ct))
            {
                filled++;
            }
            await keycloak.EnsureUserAttributeAsync(realm, id, "mattermost_username", MattermostUsername(username), ct);
            await keycloak.EnsureUserAttributeAsync(realm, id, "gitea_username", GiteaUsername(username), ct);
        }
        _logger.LogInformation(
            "Companion attributes checked for {Total} realm user(s); {Filled} were missing them.",
            users.Count, filled);
    }

    /// <summary>
    /// Derives a stable positive numeric id from a username via a 32-bit FNV-1a hash.
    /// Mattermost's OAuth user API requires an integer id; Keycloak's subject is a UUID,
    /// so we expose this deterministic value as the per-user "mattermost_id" attribute.
    /// </summary>
    private static string MattermostId(string username)
    {
        uint hash = 2166136261;
        foreach (var c in username)
        {
            hash ^= c;
            hash *= 16777619;
        }
        return ((long)hash).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The username Mattermost should show for a realm user (exposed as the
    /// "mattermost_username" attribute and mapped into the SSO client's username/login
    /// claims). Identical to the realm username except for "admin": that's a reserved route
    /// name in Mattermost, whose signup would fall back to a random string, so the seeded
    /// admin surfaces as "sysadmin" instead.
    /// </summary>
    private static string MattermostUsername(string username) =>
        string.Equals(username, "admin", StringComparison.OrdinalIgnoreCase) ? "sysadmin" : username;

    /// <summary>
    /// The account name Gitea should use for a realm user (exposed as the "gitea_username"
    /// attribute and mapped into the SSO client's "nickname" claim, which is where Gitea is
    /// configured to read it from). Identical to the realm username except for "admin", which
    /// Gitea reserves for its own routes and refuses to create.
    /// <para>
    /// The substitute is "siteadmin" because that is the local Gitea administrator the
    /// companion's oidc-setup.sh creates, with this same user's email. Signing in then fails
    /// creation with "already exists" rather than "name is reserved", which is the difference
    /// between Gitea linking the two accounts and returning a 500 - it only attempts the link
    /// after the former. Rename it in one place and the other stops working, so the two are
    /// deliberately spelled the same and cross-referenced.
    /// </para>
    /// </summary>
    private static string GiteaUsername(string username) =>
        string.Equals(username, "admin", StringComparison.OrdinalIgnoreCase) ? "siteadmin" : username;
}
