using AgilePlanner.ApiService.Resources;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Linq;
using System.Runtime.Loader;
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

            // The loader finds a plugin by asking the pointer which directory is live and then
            // loading <that directory>/<packageId>.dll, so this is the contract between installing
            // and loading. The directory's NAME is no longer part of it.
            var installed = NewInstaller(dir).ActiveDirectoryOf("AgilePlanner.Plugins.Gitea")!;
            Assert.NotNull(installed);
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
            // it behind forever - and for a content-hashed web bundle that means the directory
            // accumulates every version ever installed.
            var first = installer.ActiveDirectoryOf("AgilePlanner.Plugins.Gitea")!;
            var stale = Path.Combine(first, "web", "plugin-STALE.js");
            File.WriteAllText(stale, "// left over");

            await installer.InstallAsync("AgilePlanner.Plugins.Gitea", null, expectedIntegrity: null, CancellationToken.None);

            // Now structural rather than enforced: a reinstall never writes into the directory it
            // is replacing, so there is nothing to merge WITH. The live directory is a different
            // one, containing only what the package shipped.
            var second = installer.ActiveDirectoryOf("AgilePlanner.Plugins.Gitea")!;
            Assert.NotEqual(first, second);
            Assert.False(File.Exists(Path.Combine(second, "web", "plugin-STALE.js")));
            Assert.True(File.Exists(Path.Combine(second, "web", "plugin.json")));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }


    /// <summary>
    /// Updating a plugin whose assembly this process has ALREADY LOADED - the case that was broken.
    /// </summary>
    /// <remarks>
    /// The reported symptom was "access denied ... could not be unpacked", and then the same failure
    /// on every retry until the API was restarted. The cause was not permissions: Windows locks the
    /// file backing a loaded assembly, so the tidy-up delete of the copy being replaced threw, the
    /// install's error path treated a COMPLETED install as a failure and deleted it, and the locked
    /// leftover made the next attempt fail at its first step.
    ///
    /// The unit-level pieces are covered without a feed in <see cref="PluginInstallerDiscardTests"/>.
    /// This is here because only the whole path - real feed, real package, real load - reproduces
    /// what was actually reported.
    /// </remarks>
    /// <remarks>
    /// Every first-party plugin, not one of them. Updating worked for the four SMALL plugins and
    /// failed for the two that ship their own EF Core and Npgsql - which a single-plugin test using
    /// the smallest package could never have shown.
    /// </remarks>
    [Theory]
    [InlineData("AgilePlanner.Plugins.Gitea")]
    [InlineData("AgilePlanner.Plugins.WikiJs")]
    [InlineData("AgilePlanner.Plugins.Triage")]
    [InlineData("AgilePlanner.Plugins.Jenkins")]
    [InlineData("AgilePlanner.Plugins.PlanningPoker")]
    public async Task UpdatingAPluginThisProcessHasLoadedSucceeds(string packageId)
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(Feed), "AGP_TEST_PLUGIN_FEED is not set.");
        var dir = TempDir();
        try
        {
            var installer = NewInstaller(dir);
            var first = await installer.InstallAsync(
                packageId, version: null, expectedIntegrity: null, CancellationToken.None);
            Assert.True(first.Installed, first.Message);

            // Load it the way the host does: the plugin's entry assembly AND everything beside it,
            // because that is what a plugin with its own dependencies actually does at runtime. The
            // whole directory then holds locks, not just one file - which is the condition the two
            // nine-file plugins were failing under.
            var firstDir = installer.ActiveDirectoryOf(packageId)!;
            var context = new AssemblyLoadContext($"installed-{packageId}", isCollectible: false);
            foreach (var dll in Directory.GetFiles(firstDir, "*.dll"))
            {
                try { context.LoadFromAssemblyPath(dll); } catch (BadImageFormatException) { }
            }

            var second = await installer.InstallAsync(
                packageId, version: null, expectedIntegrity: null, CancellationToken.None);

            Assert.True(second.Installed, second.Message);

            // The update went to a NEW directory and the pointer moved to it; the loaded one was
            // never renamed or deleted, which is why this no longer depends on winning a race.
            var secondDir = installer.ActiveDirectoryOf(packageId)!;
            Assert.NotEqual(firstDir, secondDir);
            Assert.True(File.Exists(Path.Combine(secondDir, $"{packageId}.dll")));
            Assert.True(File.Exists(Path.Combine(secondDir, $"{packageId}.deps.json")));
            Assert.True(File.Exists(Path.Combine(firstDir, $"{packageId}.dll")));
        }
        finally
        {
            // Best effort: the loaded assemblies make this undeletable on Windows, which is the
            // condition under test. This is a temp directory and the OS clears it.
            try { Directory.Delete(dir, recursive: true); } catch (Exception) { }
        }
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
    public void UninstallUnreferencesThePluginWithoutTouchingItsFiles()
    {
        var dir = TempDir();
        try
        {
            // A flat directory with no pointer file, which is what an upgrade from the old layout
            // looks like. It is adopted as the active version, so uninstall must handle it.
            var installed = Path.Combine(dir, "AgilePlanner.Plugins.Gitea");
            Directory.CreateDirectory(Path.Combine(installed, "web"));
            File.WriteAllText(Path.Combine(installed, "AgilePlanner.Plugins.Gitea.dll"), "x");

            var installer = NewInstaller(dir);
            var result = installer.Uninstall("AgilePlanner.Plugins.Gitea");

            Assert.True(result.Installed, result.Message);
            // No longer installed as far as anything that asks is concerned...
            Assert.Null(installer.ActiveDirectoryOf("AgilePlanner.Plugins.Gitea"));
            Assert.Empty(installer.InstalledPackageIds());
            // ...but nothing was deleted. That is the whole change: there is no delete of a loaded
            // assembly to fail, so uninstall cannot fail the way it used to. The directory goes at
            // the next startup, when nothing holds it.
            Assert.True(Directory.Exists(installed));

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
    public void StartupCollectsDirectoriesNothingPointsAt()
    {
        var dir = TempDir();
        try
        {
            // One live plugin, one version it replaced, and one left by an install that died before
            // it could point anywhere. Only the first is referenced.
            var installer = NewInstaller(dir);
            Directory.CreateDirectory(Path.Combine(dir, "AgilePlanner.Plugins.Jenkins@2.2.0"));
            Directory.CreateDirectory(Path.Combine(dir, "AgilePlanner.Plugins.Jenkins@2.1.0"));
            Directory.CreateDirectory(Path.Combine(dir, "AgilePlanner.Plugins.Gitea@1.0.0"));
            PluginState.Write(dir, new PluginState
            {
                Plugins =
                {
                    ["AgilePlanner.Plugins.Jenkins"] = new PluginStateEntry
                    {
                        Active = new PluginVersionRef("AgilePlanner.Plugins.Jenkins@2.2.0", "2.2.0"),
                        Previous = new PluginVersionRef("AgilePlanner.Plugins.Jenkins@2.1.0", "2.1.0"),
                    },
                },
            });

            installer.CollectGarbage();

            Assert.True(Directory.Exists(Path.Combine(dir, "AgilePlanner.Plugins.Jenkins@2.2.0")));
            // The retained previous version stays: it is what makes a rollback a pointer swap
            // rather than a re-download.
            Assert.True(Directory.Exists(Path.Combine(dir, "AgilePlanner.Plugins.Jenkins@2.1.0")));
            // Referenced by nothing, so it is garbage - whatever it happens to be named. The old
            // sweep matched three suffixes and would have kept this forever.
            Assert.False(Directory.Exists(Path.Combine(dir, "AgilePlanner.Plugins.Gitea@1.0.0")));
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
