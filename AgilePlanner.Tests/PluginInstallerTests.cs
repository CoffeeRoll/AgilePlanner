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
    private static readonly string? Catalog = Environment.GetEnvironmentVariable("AGP_TEST_PLUGIN_CATALOG");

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
    public async Task InstallsWhatARealCatalogDescribes()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(Feed) || string.IsNullOrWhiteSpace(Catalog),
            "AGP_TEST_PLUGIN_FEED and AGP_TEST_PLUGIN_CATALOG are not set.");

        var dir = TempDir();
        try
        {
            // The whole pipeline, with nothing stubbed: a catalog generated from published
            // packages, served over HTTP, describing a hash that the installer then verifies the
            // downloaded bytes against. Every piece of this was built separately, and this is the
            // only thing that proves they agree.
            var services = new ServiceCollection();
            services.AddHttpClient("plugin-installer", c => c.Timeout = TimeSpan.FromSeconds(60));
            var provider = services.BuildServiceProvider();
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Plugins:Directory"] = dir,
                    ["Plugins:Feed"] = Feed,
                    ["Plugins:Catalogs:0"] = Catalog,
                })
                .Build();

            var reader = new PluginCatalogReader(
                provider.GetRequiredService<IHttpClientFactory>(), configuration,
                InMemoryDb.NewContext("install-" + Guid.NewGuid().ToString("N")),
                NullLogger<PluginCatalogReader>.Instance);

            var found = await reader.FindAsync("AgilePlanner.Plugins.Gitea", null, CancellationToken.None);
            Assert.NotNull(found);
            var (plugin, version) = found!.Value;

            // What the confirmation dialog will show. If any of it is missing, the dialog has a
            // blank field and the administrator is agreeing to something unstated.
            Assert.True(version.Compatible, version.IncompatibleReason);
            Assert.False(string.IsNullOrWhiteSpace(version.License));
            Assert.False(string.IsNullOrWhiteSpace(version.Integrity));
            Assert.NotEmpty(version.Capabilities.Required);

            var installer = new PluginInstaller(
                provider.GetRequiredService<IHttpClientFactory>(), configuration,
                NullLogger<PluginInstaller>.Instance);

            var result = await installer.InstallAsync(
                plugin.Id, version.Version, version.Integrity, CancellationToken.None);

            Assert.True(result.Installed, result.Message);
            var installed = Path.Combine(dir, plugin.Id);
            Assert.True(File.Exists(Path.Combine(installed, plugin.Id + ".dll")));
            Assert.True(File.Exists(Path.Combine(installed, "web", "plugin.json")));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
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
    public void UninstallRemovesThePluginDirectory()
    {
        var dir = TempDir();
        try
        {
            var installed = Path.Combine(dir, "AgilePlanner.Plugins.Gitea");
            Directory.CreateDirectory(Path.Combine(installed, "web"));
            File.WriteAllText(Path.Combine(installed, "AgilePlanner.Plugins.Gitea.dll"), "x");

            var result = NewInstaller(dir).Uninstall("AgilePlanner.Plugins.Gitea");

            Assert.True(result.Installed, result.Message);
            Assert.False(Directory.Exists(installed));
            // The caller has to be told the server half keeps running until the restart, because
            // nothing else will say so and the plugin will visibly still work.
            Assert.Contains("restart", result.Message, StringComparison.OrdinalIgnoreCase);
            // And that what it stored is still there, since that is the question anyone hesitates
            // over before clicking Remove.
            Assert.Contains("kept", result.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void UninstallRefusesAnIdThatCouldEscapeThePluginsDirectory()
    {
        var dir = TempDir();
        try
        {
            // The id becomes a directory name here too, and this one DELETES rather than writes.
            foreach (var bad in new[] { "../evil", "..\evil", "a/b" })
            {
                var result = NewInstaller(dir).Uninstall(bad);
                Assert.False(result.Installed);
                Assert.Contains("not a valid package id", result.Message);
            }
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void UninstallSaysSoWhenThereIsNothingToRemove()
    {
        var dir = TempDir();
        try
        {
            var result = NewInstaller(dir).Uninstall("AgilePlanner.Plugins.NotHere");

            Assert.False(result.Installed);
            // Points at the other possibility rather than just failing: a plugin that shipped with
            // the server is removed on the server, and this is where somebody would look first.
            Assert.Contains("not installed here", result.Message);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void StartupClearsDirectoriesAnEarlierUninstallCouldOnlyRenameAside()
    {
        var dir = TempDir();
        try
        {
            // What an uninstall leaves on Windows, where a loaded assembly's file cannot be
            // deleted. Nothing holds it at startup, so that is when it goes.
            Directory.CreateDirectory(Path.Combine(dir, "AgilePlanner.Plugins.Gitea.removed"));
            Directory.CreateDirectory(Path.Combine(dir, "AgilePlanner.Plugins.Jenkins"));

            NewInstaller(dir).PurgeRemoved();

            Assert.False(Directory.Exists(Path.Combine(dir, "AgilePlanner.Plugins.Gitea.removed")));
            // And leaves everything else alone.
            Assert.True(Directory.Exists(Path.Combine(dir, "AgilePlanner.Plugins.Jenkins")));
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
