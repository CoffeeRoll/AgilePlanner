namespace AgilePlanner.IdentityProvisioner;

public class KeycloakOptions
{
    public const string SectionName = "Keycloak";

    public string Realm { get; set; } = "agileplanner";
    public string AdminUsername { get; set; } = "admin";
    public string AdminPassword { get; set; } = "admin";
    public string WebClientId { get; set; } = "StoreWeb";

    /// <summary>Public PKCE client id used by the React SPA (AgilePlanner.WebReact).</summary>
    public string SpaClientId { get; set; } = "agileplanner-spa";

    public string WebScope { get; set; } = "store:all";
    public string ApiAudience { get; set; } = "account";
    public DefaultUserOptions DefaultUser { get; set; } = new();

    /// <summary>
    /// Non-admin users for exercising the normal (non-admin) and multi-user workflows
    /// (e.g. planning poker needs several voters). They are NOT granted the realm "admin"
    /// role and start with no project memberships, so a project admin must add them
    /// before they can access anything.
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
