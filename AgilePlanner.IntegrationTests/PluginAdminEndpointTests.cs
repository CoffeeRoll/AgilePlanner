using System.Net;
using System.Net.Http.Json;
using System.Threading.Tasks;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// The plugin administration endpoints, reached the way an administrator reaches them.
/// </summary>
/// <remarks>
/// These are the endpoints that install code into the running application, add the catalogs it is
/// fetched from, and restart the API. Everything about them had been verified one layer below the
/// authorization attribute, which is the one layer where being wrong is silent.
/// </remarks>
[Collection(nameof(AuthenticatedApiCollection))]
public class PluginAdminEndpointTests(AuthenticatedApi api)
{
    private const string Base = "/api/v1/system/plugins";
    private const string Available = Base + "/available";
    private const string Catalogs = Base + "/catalogs";

    [Fact]
    public async Task AnAdministratorCanListWhatIsOnOffer()
    {
        var response = await api.Admin.GetAsync(Available, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task AnUnauthenticatedCallerIsRefused()
    {
        var response = await api.Anonymous.GetAsync(Available, TestContext.Current.CancellationToken);

        // 401 rather than 200-with-empty-list. A read that quietly succeeds for anyone is how a
        // catalog URL, and the fact that a plugin is installed at all, leaks.
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task InstallingIsRefusedWithoutAuthorization()
    {
        var response = await api.Anonymous.PostAsJsonAsync(Base + "/install",
            new { packageId = "AgilePlanner.Plugins.Triage", version = "2.0.0" },
            TestContext.Current.CancellationToken);

        // The one that matters most: this endpoint downloads a package and loads its assemblies
        // into the running process.
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task RestartingIsRefusedWithoutAuthorization()
    {
        var response = await api.Anonymous.PostAsync(Base + "/restart", content: null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AddingACatalogIsRefusedWithoutAuthorization()
    {
        var response = await api.Anonymous.PostAsJsonAsync(Catalogs,
            new { url = "http://example.invalid/catalog.json" },
            TestContext.Current.CancellationToken);

        // A catalog is where installable code comes from, so writing one is as consequential as
        // installing.
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task InstallingAPluginThatIsNotOfferedIsRefused()
    {
        var response = await api.Admin.PostAsJsonAsync(Base + "/install",
            new { packageId = "Definitely.Not.A.Real.Plugin", version = "1.0.0" },
            TestContext.Current.CancellationToken);

        // Authorized, and still refused: being an administrator is permission to install from a
        // configured catalog, not permission to name an arbitrary package.
        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.True(
            response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound,
            $"Expected a 4xx refusal naming the problem, got {(int)response.StatusCode}.");
    }
}

[CollectionDefinition(nameof(AuthenticatedApiCollection))]
public class AuthenticatedApiCollection : ICollectionFixture<AuthenticatedApi>;
