using AgilePlanner.ApiService.Resources;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.Tests;

/// <summary>
/// Installing a plugin from a NuGet feed (Specs/FrontendPlugins.md phase 5).
/// </summary>
/// <remarks>
/// An INTEGRATION test against a real feed, because the parts worth testing are the parts that
/// talk to one: resolving the feed's own service index, picking a version, and unpacking a package
/// into the exact directory shape the loader expects. A mocked feed would only assert that the
/// code does what it was written to do.
///
/// Gated on AGP_TEST_PLUGIN_FEED being set, which is a deliberate choice over a silent skip: a
/// test that quietly passes when its subject is unreachable is worse than one that is obviously
/// not running. Set it to a v3 index.json to run these.
/// </remarks>
public class PluginInstallerTests
{
    private static readonly string? Feed = Environment.GetEnvironmentVariable("AGP_TEST_PLUGIN_FEED");

    private static PluginInstaller NewInstaller(string installDir)
    {
        var services = new ServiceCollection();
        services.AddHttpClient("plugin-installer", c => c.Timeout = TimeSpan.FromSeconds(60));
        var provider = services.BuildServiceProvider();

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Plugins:Directory"] = installDir,
                ["Plugins:Feed"] = Feed,
            })
            .Build();

        return new PluginInstaller(
            provider.GetRequiredService<IHttpClientFactory>(),
            configuration,
            NullLogger<PluginInstaller>.Instance);
    }

    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "agp-install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public async Task InstallsAPluginIntoTheLayoutTheLoaderExpects()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(Feed), "AGP_TEST_PLUGIN_FEED is not set.");
        var dir = TempDir();
        try
        {
            var result = await NewInstaller(dir).InstallAsync(
                "AgilePlanner.Plugins.Gitea", version: null, expectedIntegrity: null, CancellationToken.None);

            Assert.True(result.Installed, result.Message);

            // The loader finds a plugin by <directory>/<directory>.dll, so this exact shape is the
            // contract between installing and loading.
            var installed = Path.Combine(dir, "AgilePlanner.Plugins.Gitea");
            Assert.True(File.Exists(Path.Combine(installed, "AgilePlanner.Plugins.Gitea.dll")));
            Assert.True(File.Exists(Path.Combine(installed, "AgilePlanner.Plugins.Gitea.deps.json")));

            // And the frontend half beside it, which is what the manifest endpoint serves.
            Assert.True(File.Exists(Path.Combine(installed, "web", "plugin.json")));

            // The contract assemblies must NOT be here: the host provides them, and a copy would
            // be silently ignored by the load context or, worse, load first.
            Assert.False(File.Exists(Path.Combine(installed, "AgilePlanner.PluginSdk.dll")));

            // The message has to say the backend needs a restart, because nothing else will.
            Assert.Contains("restart", result.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task ReinstallingReplacesRatherThanMerges()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(Feed), "AGP_TEST_PLUGIN_FEED is not set.");
        var dir = TempDir();
        try
        {
            var installer = NewInstaller(dir);
            await installer.InstallAsync("AgilePlanner.Plugins.Gitea", null, expectedIntegrity: null, CancellationToken.None);

            // A file from a previous version that the new one no longer ships. Merging would leave
            // it behind forever — and for a content-hashed web bundle that means the directory
            // accumulates every version ever installed.
            var stale = Path.Combine(dir, "AgilePlanner.Plugins.Gitea", "web", "plugin-STALE.js");
            File.WriteAllText(stale, "// left over");

            await installer.InstallAsync("AgilePlanner.Plugins.Gitea", null, expectedIntegrity: null, CancellationToken.None);

            Assert.False(File.Exists(stale));
            Assert.True(File.Exists(Path.Combine(dir, "AgilePlanner.Plugins.Gitea", "web", "plugin.json")));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task ListsWhatTheFeedOffersAndExcludesTheSdk()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(Feed), "AGP_TEST_PLUGIN_FEED is not set.");

        var available = await NewInstaller(TempDir()).SearchAsync(null, CancellationToken.None);

        Assert.NotEmpty(available);
        Assert.Contains(available, p => p.Id.Equals("AgilePlanner.Plugins.Gitea", StringComparison.OrdinalIgnoreCase));
        // The SDK packages share the feed and are not installable — offering them would produce a
        // directory the loader then reports as having no entry point.
        Assert.DoesNotContain(available, p => p.Id.Contains("PluginSdk", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RefusesAPackageWhoseBytesDoNotMatchTheCatalog()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(Feed), "AGP_TEST_PLUGIN_FEED is not set.");
        var dir = TempDir();
        try
        {
            // A hash that is carried and never checked looks like a guarantee and is not one.
            // The point of showing an administrator a plugin's permissions is that what gets
            // installed is what they were shown, and only this check enforces that.
            var result = await NewInstaller(dir).InstallAsync(
                "AgilePlanner.Plugins.Gitea", null,
                expectedIntegrity: "sha384-thisIsNotTheHashOfAnyRealPackageAtAll==",
                CancellationToken.None);

            Assert.False(result.Installed);
            Assert.Contains("does not match what the catalog describes", result.Message);
            // And nothing was written: a refused package must not leave a directory behind for
            // the loader to find at the next restart.
            Assert.Empty(Directory.GetDirectories(dir));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task RefusesAPackageIdThatCouldEscapeThePluginsDirectory()
    {
        // No feed needed: the id is rejected before anything is fetched. It becomes a directory
        // name, so a separator in it is a path traversal with the API's own permissions.
        var dir = TempDir();
        try
        {
            foreach (var bad in new[] { "../evil", "..\\evil", "a/b", "C:\\evil" })
            {
                var result = await NewInstaller(dir).InstallAsync(bad, null, expectedIntegrity: null, CancellationToken.None);
                Assert.False(result.Installed);
                Assert.Contains("not a valid package id", result.Message);
            }
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
