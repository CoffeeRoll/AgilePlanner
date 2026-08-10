using AgilePlanner.ApiService.Services;
using System.Security.Claims;

namespace AgilePlanner.Tests;

/// <summary>
/// Reading the realm_access claim that decides who is a system administrator.
/// </summary>
/// <remarks>
/// Every consequential plugin action - installing, adding a catalog, restarting the API - is gated
/// on this one method, so a parsing mistake here is not a wrong answer but an open door. It reads
/// a claim whose value is a JSON string, which is exactly the shape that fails quietly on
/// malformed input.
///
/// It lived in ProviderUrlParsingTests, and travelled to the plugins repository when that file
/// moved - carrying a test of CORE with it. Back where its subject is.
/// </remarks>
public class SystemAdminClaimTests
{

    [Theory]
    [InlineData("""{"roles":["admin","user"]}""", true)]
    [InlineData("""{"roles":["user"]}""", false)]
    [InlineData("not json", false)]
    public void SystemAdmin_parses_the_realm_access_claim(string realmAccess, bool expected)
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("realm_access", realmAccess)]));
        Assert.Equal(expected, AgilePlanner.ApiService.Services.SystemAdmin.IsSystemAdmin(principal));
    }

    [Fact]
    public void SystemAdmin_denies_when_claim_is_missing()
        => Assert.False(AgilePlanner.ApiService.Services.SystemAdmin.IsSystemAdmin(new ClaimsPrincipal()));
}
