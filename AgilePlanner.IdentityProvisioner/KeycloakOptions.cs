using AgilePlanner.ServiceDefaults;
namespace AgilePlanner.IdentityProvisioner;

public class KeycloakOptions
{
    public const string SectionName = "Keycloak";

    public string Realm { get; set; } = IdentityDefaults.Realm;
    public string AdminUsername { get; set; } = "admin";
    public string AdminPassword { get; set; } = "admin";
    public string WebClientId { get; set; } = "StoreWeb";

    /// <summary>
    /// Public PKCE client id used by the React SPA (AgilePlanner.WebReact).
    /// </summary>
    public string SpaClientId { get; set; } = "agileplanner-spa";

    public string WebScope { get; set; } = "store:all";

    /// <summary>
    /// The client id the API validates the token audience against, and the client the audience
    /// mapper on the web and SPA clients points at.
    /// </summary>
    /// <remarks>
    /// Deliberately NOT "account", which is what this was until the pre-release review. Every
    /// token the realm issues carries "account", including tokens minted for the companion
    /// services' confidential clients, so validating it proved only that the caller had signed in
    /// somewhere in the realm. A dedicated client makes "meant for this API" expressible.
    /// <para>
    /// Changing this is a two-sided change: the API must be told the same value
    /// (Keycloak:Audiences), and every already-issued token keeps the old one until it refreshes.
    /// </para>
    /// </remarks>
    public string ApiAudience { get; set; } = IdentityDefaults.ApiAudience;

    // Confidential OIDC clients for the companion services (Gitea + Wiki.js). They live in the
    // same realm, so every realm user can sign in to them via Keycloak. The secrets are supplied
    // by the AppHost as shared parameters so the provisioner and the containers agree on them.
    public string GiteaClientId { get; set; } = "gitea";
    public string GiteaClientSecret { get; set; } = "gitea-dev-secret";
    public string WikiClientId { get; set; } = "wikijs";
    public string WikiClientSecret { get; set; } = "wikijs-dev-secret";
    public string JenkinsClientId { get; set; } = "jenkins";
    public string JenkinsClientSecret { get; set; } = "jenkins-dev-secret";
    /// <summary>
    /// The package registry AgilePlanner installs its plugins from
    /// (Specs/ArtifactKeeperDeployment.md). Deployed by the Compose bundle rather than the
    /// AppHost, so in development this client exists and nothing signs in against it.
    /// </summary>
    public string ArtifactKeeperClientId { get; set; } = "artifactkeeper";
    public string ArtifactKeeperClientSecret { get; set; } = "artifactkeeper-dev-secret";

    /// <summary>
    /// Grafana, when the deployment enables telemetry (Specs/Telemetry.md). Unlike the companions
    /// above it also needs the realm's ROLES in its tokens, because Grafana decides whether
    /// somebody is an administrator or nobody at all from a claim rather than from a group
    /// membership it could look up - see <see cref="KeycloakAdminClient.GrafanaClientMappers"/>.
    /// </summary>
    public string GrafanaClientId { get; set; } = "grafana";
    public string GrafanaClientSecret { get; set; } = "grafana-dev-secret";

    public DefaultUserOptions DefaultUser { get; set; } = new();

    /// <summary>
    /// Whether this deployment defines the realm's users at all. ON by default, which is the
    /// bundled-Keycloak demo: <see cref="DefaultUser"/> is created and given the "admin" role.
    /// <para>
    /// Turn it OFF for a realm backed by anything else - a federated directory, or an existing
    /// Keycloak somebody already runs. Seeding into such a realm creates a LOCAL account with the
    /// same username as a real one but a different subject, so the two produce different
    /// application profiles and which one a person gets depends on where they signed in
    /// (Specs/FederatedIdentity.md).
    /// </para>
    /// <para>
    /// Distinct from <see cref="SeedMemberUsers"/>, which only governs the extra test accounts.
    /// This one governs all of them, the admin included; there was previously no way to decline
    /// that account.
    /// </para>
    /// </summary>
    public bool SeedUsers { get; set; } = true;

    /// <summary>
    /// Whether to seed <see cref="MemberUsers"/>. Requires <see cref="SeedUsers"/>. OFF unless
    /// something asks for them, because their passwords are the literals below - fine for a
    /// development stack on a laptop, and three known-credential accounts on anything reachable. The AppHost opts in; a real
    /// deployment leaves it alone and adds people through Keycloak.
    /// <para>
    /// Note the default cannot simply be an empty <see cref="MemberUsers"/> list overridden in
    /// development: the configuration binder APPENDS to an existing collection rather than
    /// replacing it, so a populated default here could never be cleared by configuration. It
    /// takes a separate flag.
    /// </para>
    /// </summary>
    public bool SeedMemberUsers { get; set; }

    /// <summary>
    /// Non-admin users for exercising the normal (non-admin) and multi-user workflows
    /// (e.g. planning poker needs several voters). They are NOT granted the realm "admin"
    /// role and start with no project memberships, so a project admin must add them
    /// before they can access anything. Only seeded when <see cref="SeedMemberUsers"/> is set.
    /// </summary>
    public List<DefaultUserOptions> MemberUsers { get; set; } =
    [
        new()
        {
            Username = "member",
            Password = "Member123!",
            Email = "member@agileplanner.local",
            FirstName = "Test",
            LastName = "Member",
        },
        new()
        {
            Username = "alice",
            Password = "Alice123!",
            Email = "alice@agileplanner.local",
            FirstName = "Alice",
            LastName = "Nguyen",
        },
        new()
        {
            Username = "bob",
            Password = "Bob123!",
            Email = "bob@agileplanner.local",
            FirstName = "Bob",
            LastName = "Ramirez",
        },
    ];
}

public class DefaultUserOptions
{
    public string Username { get; set; } = "admin";
    public string Password { get; set; } = "Admin123!";
    public string Email { get; set; } = "admin@agileplanner.local";
    public string FirstName { get; set; } = "Default";
    public string LastName { get; set; } = "Admin";
}
