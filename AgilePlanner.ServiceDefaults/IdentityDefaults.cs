namespace AgilePlanner.ServiceDefaults;

/// <summary>
/// Identity values the API and the identity provisioner have to agree on exactly.
/// </summary>
/// <remarks>
/// They live here because both projects reference this one and neither references the other, and
/// because disagreement between them is invisible until it is total: the provisioner writes an
/// audience into every token, the API refuses every token that does not carry the one it expects,
/// and a typo in either is not a degraded feature but a realm where nobody can sign in.
/// <para>
/// Keeping them as a shared constant is stronger than a test asserting two literals match. There
/// is only one literal.
/// </para>
/// </remarks>
public static class IdentityDefaults
{
    /// <summary>
    /// The Keycloak realm both sides assume when configuration does not say otherwise.
    /// </summary>
    public const string Realm = "agileplanner";

    /// <summary>
    /// The client id the API validates the token audience against.
    /// </summary>
    /// <remarks>
    /// Deliberately not Keycloak's built-in "account", which every token in the realm carries,
    /// including those minted for the companion services' confidential clients (Gitea, Wiki.js,
    /// Jenkins, ArtifactKeeper). Validating "account" proved only that the caller had signed in
    /// somewhere in the realm, which is not the same as "this token was meant for the planner".
    /// </remarks>
    public const string ApiAudience = "agileplanner-api";
}
