using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AgilePlanner.IdentityProvisioner;

/// <summary>
/// Runs once at startup: provisions the Keycloak realm, clients, scope and roles, optionally seeds
/// users and their application rows, then exits so dependents can continue.
/// </summary>
/// <remarks>
/// Seeding users is optional; everything else is not. A realm whose users come from a federated
/// directory still needs every client, scope, role and per-user companion attribute created here,
/// so <see cref="KeycloakOptions.SeedUsers"/> turns off the users alone
/// (Specs/FederatedIdentity.md).
/// </remarks>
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
            // Permit custom user attributes (needed for Gitea's per-user "gitea_username").
            await keycloak.EnsureUnmanagedUserAttributesAsync(options.Realm, stoppingToken);

            // The audience the API validates against. Created before the web clients, because
            // their audience mapper names it.
            await keycloak.EnsureApiClientAsync(options.Realm, options.ApiAudience, stoppingToken);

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
            // ArtifactKeeper needs the realm's roles, like Grafana below and for the same reason:
            // it decides who is an administrator from a claim. Without them every federated user
            // arrives as an ordinary account and somebody has to flip a flag in its database.
            await keycloak.EnsureConfidentialClientAsync(
                options.Realm, options.ArtifactKeeperClientId, options.ArtifactKeeperClientSecret, stoppingToken,
                KeycloakAdminClient.ArtifactKeeperClientMappers());
            // Grafana, when telemetry is enabled. Created unconditionally, like ArtifactKeeper
            // above: an unused client costs nothing, and making it conditional would mean a realm
            // provisioned before telemetry was turned on could not federate without re-running
            // this Job with different configuration.
            await keycloak.EnsureConfidentialClientAsync(
                options.Realm, options.GrafanaClientId, options.GrafanaClientSecret, stoppingToken,
                KeycloakAdminClient.GrafanaClientMappers());

            // The role exists whether or not anyone is seeded to hold it. Where users come from a
            // directory it is granted through a group mapping instead, and that mapping needs
            // something to point at (Specs/FederatedIdentity.md).
            var adminRole = await keycloak.EnsureRealmRoleAsync(options.Realm, "admin", stoppingToken);

            if (!options.SeedUsers)
            {
                // This realm takes its users from somewhere else - a directory federated into
                // Keycloak, or another identity provider entirely.
                //
                // Seeding here would not merely duplicate them. It creates a LOCAL account with the
                // same username as a real one but a different subject, and therefore a second
                // application profile; which of the two a person gets then depends on which account
                // they happened to sign in as. That is worse than not seeding at all.
                //
                // Note what still runs below: the attribute backfill. Every user in a federated
                // realm arrives without the companion attributes, so it stops being a tidy-up for
                // stragglers and becomes the only thing between a directory user and a companion
                // login that fails AFTER authenticating successfully.
                _logger.LogInformation(
                    "Not seeding realm users: Keycloak:SeedUsers is off, so this realm is expected " +
                    "to take its users from elsewhere. Nobody holds the 'admin' role until it is " +
                    "granted, by a group mapping or by hand in Keycloak.");
            }
            else
            {
                // Admin user (gets the realm "admin" role).
                var adminId = await keycloak.EnsureUserAsync(options.DefaultUser, options.Realm, stoppingToken);
                await keycloak.AssignRealmRoleAsync(options.Realm, adminId, adminRole, stoppingToken);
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
                        options.Realm, memberId, "gitea_username", GiteaUsername(memberUser.Username), stoppingToken);
                    await SeedApplicationUserAsync(scope.ServiceProvider, memberId, memberUser, stoppingToken);
                }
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
    /// Gitea reads its account name from the "nickname" claim, which is fed by the computed
    /// "gitea_username" attribute rather than the realm username - "admin" is reserved for Gitea's
    /// own routes. A user added directly in Keycloak has no such attribute, authenticates
    /// successfully, and then cannot be provisioned an account. The realm is the user directory, so
    /// anyone in it needs to work, not only the accounts that happened to be seeded.
    /// </para>
    /// <para>
    /// Idempotent: <see cref="KeycloakAdminClient.EnsureUserAttributeAsync"/> leaves an existing
    /// value alone, so a name a companion has already recorded never moves underneath it.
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
            if (await keycloak.EnsureUserAttributeAsync(realm, id, "gitea_username", GiteaUsername(username), ct))
            {
                filled++;
            }
        }
        _logger.LogInformation(
            "Companion attributes checked for {Total} realm user(s); {Filled} were missing them.",
            users.Count, filled);
    }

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
