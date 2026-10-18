using AgilePlanner.ApiService.Resources;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text;

namespace AgilePlanner.Tests;

/// <summary>
/// Reading plugin catalogs (Specs/PluginInstallation.md).
/// </summary>
/// <remarks>
/// Served over real HTTP from an in-process listener rather than mocked, because the behaviour
/// worth pinning is what happens to a catalog that does not answer - and a mock that is told to
/// throw proves only that the code handles the exception it was told to throw.
/// </remarks>
public class PluginCatalogReaderTests : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly Dictionary<string, string> _documents = [];
    private readonly string _prefix;

    public PluginCatalogReaderTests()
    {
        // A port nobody else is on, chosen once and reused for every route this test serves.
        var port = 18700 + Random.Shared.Next(200);
        _prefix = $"http://localhost:{port}/";
        _listener.Prefixes.Add(_prefix);
        _listener.Start();
        _ = Task.Run(Serve);
    }

    private async Task Serve()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await _listener.GetContextAsync(); }
            catch { return; } // listener stopped
            var path = context.Request.Url!.AbsolutePath.TrimStart('/');
            if (_documents.TryGetValue(path, out var body))
            {
                var bytes = Encoding.UTF8.GetBytes(body);
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(bytes);
            }
            else
            {
                context.Response.StatusCode = 404;
            }
            context.Response.Close();
        }
    }

    /// <summary>
    /// Publishes a catalog at a path and returns its URL.
    /// </summary>
    private string Serve(string name, string json)
    {
        _documents[name] = json;
        return _prefix + name;
    }

    private PluginCatalogReader NewReader(params string[] catalogUrls)
    {
        var services = new ServiceCollection();
        services.AddHttpClient("plugin-installer", c => c.Timeout = TimeSpan.FromSeconds(10));
        var provider = services.BuildServiceProvider();

        var settings = new Dictionary<string, string?>();
        for (var i = 0; i < catalogUrls.Length; i++)
        {
            settings[$"Plugins:Catalogs:{i}"] = catalogUrls[i];
        }

        return new PluginCatalogReader(
            provider.GetRequiredService<IHttpClientFactory>(),
            new ConfigurationBuilder().AddInMemoryCollection(settings).Build(),
            // No catalogs added through the UI: these tests are about the deployment's own, and
            // an empty table keeps each one to a single source of catalogs.
            InMemoryDb.NewContext("catalogs-" + Guid.NewGuid().ToString("N")),
            NullLogger<PluginCatalogReader>.Instance);
    }

    /// <summary>
    /// A catalog offering one plugin at the given SDK ranges, newest first.
    /// </summary>
    /// <summary>
    /// The SDK major THIS host provides, read the way PluginCatalogReader.HostSdkMajor reads it.
    /// </summary>
    /// <remarks>
    /// Not the literal "^1" these tests used to carry. That was correct for as long as the SDK was
    /// 1.x and became a false assertion the moment the contract moved to 3.0.0: the catalog
    /// fixtures offered ^1, nothing matched, LatestCompatible went null and two tests failed for a
    /// reason that had nothing to do with what they were testing. The rule under test is "the same
    /// major as this host", so the fixture has to ask what that is.
    /// </remarks>
    private static string HostSdkRange =>
        $"^{typeof(IAgilePlannerPlugin).Assembly.GetName().Version?.Major ?? 1}";

    private static string CatalogWith(params string[] sdkRanges)
    {
        var versions = string.Join(",", sdkRanges.Select((sdk, i) => $$"""
        {
          "version": "1.{{sdkRanges.Length - i}}.0",
          "sdk": "{{sdk}}",
          "license": { "expression": "Apache-2.0", "url": "https://example/LICENSE" },
          "integrity": "sha384-abc",
          "hasFrontend": true,
          "ownsTables": false,
          "deprecated": false,
          "capabilities": {
            "required": ["graph:write"],
            "optional": [],
            "requiresSystemActor": false,
            "rationale": "Links a branch back to its task."
          }
        }
        """));

        return $$"""
        {
          "schema": 1,
          "name": "Test catalog",
          "publisher": { "name": "Test publisher" },
          "plugins": [
            {
              "id": "AgilePlanner.Plugins.Gitea",
              "name": "Gitea",
              "summary": "Reference Gitea repositories.",
              "versions": [ {{versions}} ]
            }
          ]
        }
        """;
    }

    [Fact]
    public async Task ReadsWhatACatalogOffers()
    {
        var reader = NewReader(Serve("catalog.json", CatalogWith("^1")));

        var result = await reader.ReadAsync(CancellationToken.None);

        var plugin = Assert.Single(result.Plugins);
        Assert.Equal("AgilePlanner.Plugins.Gitea", plugin.Id);
        Assert.Equal("Test catalog", plugin.CatalogName);
        Assert.Equal("Test publisher", plugin.Publisher);

        var version = Assert.Single(plugin.Versions);
        Assert.Equal("Apache-2.0", version.License);
        // The capabilities an administrator reads before agreeing, carried from the catalog rather
        // than discovered by installing.
        Assert.Equal(["graph:write"], version.Capabilities.Required);
        Assert.Equal("Links a branch back to its task.", version.Capabilities.Rationale);
    }

    [Fact]
    public async Task DecidesCompatibilityAgainstThisServersSdk()
    {
        // This host's own major matches; ^99 does not. Decided here rather than in the browser, so
        // there is one copy of the rule.
        var reader = NewReader(Serve("catalog.json", CatalogWith("^99", HostSdkRange)));

        var plugin = (await reader.ReadAsync(CancellationToken.None)).Plugins.Single();

        var newest = plugin.Versions.First();
        Assert.False(newest.Compatible);
        Assert.Equal("plugins.sdkNewer", newest.IncompatibleReason?.Code);
        Assert.Equal(99, newest.IncompatibleReason!.Args["wanted"]);
        // An incompatible version is still LISTED - hiding it makes an administrator looking for a
        // version they know exists conclude the catalog is broken.
        Assert.Equal(2, plugin.Versions.Count);

        // And an install defaults to the newest USABLE one, not the newest.
        Assert.Equal("1.1.0", plugin.LatestCompatible!.Version);
    }

    [Fact]
    public async Task RefusesAnSdkRangeItCannotRead()
    {
        var reader = NewReader(Serve("catalog.json", CatalogWith(">=1 <3")));

        var version = (await reader.ReadAsync(CancellationToken.None)).Plugins.Single().Versions.Single();

        // Unreadable is treated as incompatible, not as compatible-by-default: guessing here would
        // install something against a contract nobody verified.
        Assert.False(version.Compatible);
        Assert.Equal("plugins.sdkUnreadable", version.IncompatibleReason?.Code);
    }

    [Fact]
    public async Task AnUnreachableCatalogIsReportedRatherThanDropped()
    {
        var good = Serve("catalog.json", CatalogWith("^1"));
        var missing = _prefix + "does-not-exist.json";

        var result = await NewReader(good, missing).ReadAsync(CancellationToken.None);

        // Both catalogs appear. Silently showing fewer plugins is indistinguishable from a plugin
        // having been withdrawn, and sends the administrator looking in the wrong place.
        Assert.Equal(2, result.Sources.Count);
        Assert.Contains(result.Sources, s => s.Url == missing && !s.Read && s.Error is not null);

        // And one bad catalog does not cost the others.
        Assert.Single(result.Plugins);
    }

    [Fact]
    public async Task FindsOnlyWhatACatalogDescribes()
    {
        var reader = NewReader(Serve("catalog.json", CatalogWith(HostSdkRange)));

        Assert.NotNull(await reader.FindAsync("AgilePlanner.Plugins.Gitea", null, CancellationToken.None));
        // The catalog is the trust boundary: something it does not describe cannot be installed,
        // however well-formed the request.
        Assert.Null(await reader.FindAsync("AgilePlanner.Plugins.NotOffered", null, CancellationToken.None));
        Assert.Null(await reader.FindAsync("AgilePlanner.Plugins.Gitea", "9.9.9", CancellationToken.None));
    }

    [Fact]
    public async Task NoConfiguredCatalogsMeansNothingOffered()
    {
        var result = await NewReader().ReadAsync(CancellationToken.None);

        Assert.Empty(result.Sources);
        Assert.Empty(result.Plugins);
    }

    public void Dispose()
    {
        _listener.Stop();
        ((IDisposable)_listener).Dispose();
        GC.SuppressFinalize(this);
    }
}
