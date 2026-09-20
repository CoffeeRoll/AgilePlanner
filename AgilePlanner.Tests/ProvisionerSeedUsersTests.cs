using AgilePlanner.IdentityProvisioner;
using Microsoft.Extensions.Configuration;

namespace AgilePlanner.Tests;

/// <summary>
/// The switch that decides whether this deployment defines the realm's users
/// (Specs/FederatedIdentity.md).
/// </summary>
/// <remarks>
/// Small, but the default is the whole point: a chart that already deploys Keycloak and seeds an
/// admin must keep doing so, or every existing demo install loses the account it signs in with. The
/// new behaviour has to be the one you opt IN to.
/// </remarks>
public class ProvisionerSeedUsersTests
{
    [Fact]
    public void SeedingUsersIsOnByDefault()
    {
        Assert.True(new KeycloakOptions().SeedUsers);
    }

    /// <summary>
    /// The extra test accounts stay off by default, unchanged: their passwords are literals in
    /// <see cref="KeycloakOptions"/>, so they are three known-credential accounts on anything
    /// reachable.
    /// </summary>
    [Fact]
    public void SeedingTheExtraMemberAccountsIsStillOffByDefault()
    {
        Assert.False(new KeycloakOptions().SeedMemberUsers);
    }

    /// <summary>
    /// Binds from configuration the way the deployment sets it - the chart passes
    /// <c>Keycloak__SeedUsers</c> as an environment variable, so a string is what actually arrives.
    /// </summary>
    [Theory]
    [InlineData("false", false)]
    [InlineData("False", false)]
    [InlineData("true", true)]
    public void SeedUsersBindsFromConfiguration(string configured, bool expected)
    {
        var options = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Keycloak:SeedUsers"] = configured,
            })
            .Build()
            .GetSection(KeycloakOptions.SectionName)
            .Get<KeycloakOptions>();

        Assert.NotNull(options);
        Assert.Equal(expected, options!.SeedUsers);
    }
}
