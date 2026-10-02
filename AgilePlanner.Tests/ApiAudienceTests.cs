using AgilePlanner.IdentityProvisioner;
using AgilePlanner.ServiceDefaults;
using Microsoft.Extensions.Configuration;

namespace AgilePlanner.Tests;

/// <summary>
/// The audience the API validates tokens against.
/// </summary>
/// <remarks>
/// Until the pre-release review this was Keycloak's built-in "account"
/// (Specs/CodeQualityReview.md A1). Every token the realm issues carries that value, including
/// tokens minted for the companion services' own confidential clients (Gitea, Wiki.js, Jenkins,
/// ArtifactKeeper), so validating it proved only that the caller had signed in somewhere in the
/// realm. It was not a boundary between the planner and the things deployed beside it.
///
/// What makes this worth a test rather than just a commit: reverting it is a one-word edit that
/// looks like a simplification, and nothing else in the suite would notice. The API would keep
/// working perfectly for every legitimate caller.
/// </remarks>
public class ApiAudienceTests
{
    /// <summary>
    /// The whole point. "account" is not an audience, it is a realm membership card.
    /// </summary>
    [Fact]
    public void The_api_audience_is_not_keycloaks_shared_account_audience()
    {
        Assert.NotEqual("account", IdentityDefaults.ApiAudience);
        Assert.False(string.IsNullOrWhiteSpace(IdentityDefaults.ApiAudience));
    }

    /// <summary>
    /// The provisioner writes the audience into every token; the API refuses tokens without it.
    /// If the two defaults ever disagreed, nobody could sign in - so they are one constant, and
    /// this says so out loud in case somebody is tempted to re-introduce a second literal.
    /// </summary>
    [Fact]
    public void The_provisioner_defaults_to_the_same_audience_the_api_expects()
    {
        var options = new KeycloakOptions();

        Assert.Equal(IdentityDefaults.ApiAudience, options.ApiAudience);
        Assert.Equal(IdentityDefaults.Realm, options.Realm);
    }

    /// <summary>
    /// And the provisioner's CONFIGURATION agrees, which the defaults above do not prove.
    /// </summary>
    /// <remarks>
    /// This is the gap that actually bit. The default was right and the provisioner's
    /// appsettings.json still pinned "account" from before the review, so configuration quietly
    /// won: the realm got a mapper emitting an audience the API refuses, and every bearer token
    /// came back 401. The test above passed throughout, because a default is not what the app runs
    /// on.
    /// <para>
    /// Only the AppHost was affected, which is to say development and the integration tests: the
    /// chart sets Keycloak__ApiAudience from its own values, so the deployed realm was always
    /// right. That is the worst shape for a defect like this - broken where nobody is watching and
    /// correct where everybody is.
    /// </para>
    /// </remarks>
    [Fact]
    public void The_provisioners_configuration_does_not_override_that_audience()
    {
        var options = new KeycloakOptions();
        new ConfigurationBuilder()
            .AddJsonFile("IdentityProvisioner.appsettings.json", optional: false)
            .Build()
            .GetSection(KeycloakOptions.SectionName)
            .Bind(options);

        // Bound over the defaults, exactly as the worker does it, so a value present in the file
        // is what this sees and an absent one leaves the shared constant standing.
        Assert.Equal(IdentityDefaults.ApiAudience, options.ApiAudience);
        Assert.Equal(IdentityDefaults.Realm, options.Realm);
    }

    /// <summary>
    /// The companion clients must NOT be handed the API's audience. They authenticate their own
    /// users against Keycloak and have no business holding a token the planner's API accepts.
    /// </summary>
    [Fact]
    public void No_companion_client_is_named_as_the_api_audience()
    {
        var options = new KeycloakOptions();

        foreach (var companion in new[]
                 {
                     options.GiteaClientId,
                     options.WikiClientId,
                     options.JenkinsClientId,
                     options.ArtifactKeeperClientId,
                 })
        {
            Assert.NotEqual(options.ApiAudience, companion);
        }
    }

    /// <summary>
    /// The audience is a client id, so it has to be usable as one: Keycloak's audience mapper
    /// resolves it by name against the realm's clients.
    /// </summary>
    [Fact]
    public void The_audience_is_shaped_like_a_client_id()
    {
        Assert.DoesNotContain(' ', IdentityDefaults.ApiAudience);
        Assert.Equal(IdentityDefaults.ApiAudience, IdentityDefaults.ApiAudience.Trim());
    }
}
