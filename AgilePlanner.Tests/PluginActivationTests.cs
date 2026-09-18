using AgilePlanner.ApiService.Resources;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using System.IO.Compression;
using System.Runtime.Loader;

namespace AgilePlanner.Tests;

/// <summary>
/// Activation: which directory is live, and what happens when an install fails
/// (Specs/PluginActivation.md).
/// </summary>
/// <remarks>
/// These replace a set of tests that pinned the OLD mechanism - staging directories, a
/// <c>.previous</c> rename, a rollback, and a retry loop around <see cref="Directory.Move"/>. That
/// mechanism produced four bugs in a row because it mutated directories the process had locked and
/// recovered per step; the last of them lost a race against a virus scanner and stranded the two
/// largest plugins on old versions.
///
/// What is tested here is the property that replaced it: <b>an install adds, and activation is one
/// atomic pointer swap</b>, so a failure at any point before that swap leaves the running plugin
/// exactly as it was. Note how little timing appears below - the previous design's correctness
/// depended on winning races, which is why its tests passed and it failed on a real machine.
/// </remarks>
public class PluginActivationTests
{
    private static PluginInstaller NewInstaller(string installDir)
    {
        var services = new ServiceCollection();
        services.AddHttpClient("plugin-installer");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Plugins:Directory"] = installDir })
            .Build();

        return new PluginInstaller(
            services.BuildServiceProvider().GetRequiredService<IHttpClientFactory>(),
            configuration,
            NullLogger<PluginInstaller>.Instance);
    }

    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "agp-activate-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>
    /// A minimal but VALID plugin package: a plugin/ folder with the entry assembly.
    /// </summary>
    private static byte[] Package(string packageId, string marker = "v1")
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = new StreamWriter(archive.CreateEntry($"plugin/{packageId}.dll").Open());
            entry.Write(marker);
        }
        return buffer.ToArray();
    }

    /// <summary>
    /// A valid zip that is not a plugin, so Activate throws after creating its directory.
    /// </summary>
    private static byte[] NotAPluginPackage()
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            archive.CreateEntry("lib/net10.0/whatever.dll");
        }
        return buffer.ToArray();
    }

    // -----------------------------------------------------------------------------------------
    // The pointer
    // -----------------------------------------------------------------------------------------

    [Fact]
    public void ActivatingWritesANewDirectoryAndPointsAtIt()
    {
        var root = TempDir();
        var installer = NewInstaller(root);

        installer.Activate("AgilePlanner.Plugins.Example", "2.2.0", Package("AgilePlanner.Plugins.Example"));

        var active = installer.ActiveDirectoryOf("AgilePlanner.Plugins.Example");
        Assert.Equal(Path.Combine(root, "AgilePlanner.Plugins.Example@2.2.0"), active);
        Assert.True(File.Exists(Path.Combine(active!, "AgilePlanner.Plugins.Example.dll")));
    }

    [Fact]
    public void UpdatingLeavesThePreviousVersionOnDiskAndRetained()
    {
        // Retention is what makes rollback a pointer swap rather than a re-download - a thing the
        // old design could not offer at all, because it deleted what it replaced.
        var root = TempDir();
        var installer = NewInstaller(root);
        installer.Activate("AgilePlanner.Plugins.Example", "2.1.0", Package("AgilePlanner.Plugins.Example", "old"));
        installer.Activate("AgilePlanner.Plugins.Example", "2.2.0", Package("AgilePlanner.Plugins.Example", "new"));

        Assert.Equal(Path.Combine(root, "AgilePlanner.Plugins.Example@2.2.0"),
                     installer.ActiveDirectoryOf("AgilePlanner.Plugins.Example"));
        Assert.True(Directory.Exists(Path.Combine(root, "AgilePlanner.Plugins.Example@2.1.0")));
        Assert.Equal("new", File.ReadAllText(
            Path.Combine(root, "AgilePlanner.Plugins.Example@2.2.0", "AgilePlanner.Plugins.Example.dll")));
    }

    [Fact]
    public void UpdatingAPluginWhoseAssembliesAreLoadedDoesNotTouchTheLoadedDirectory()
    {
        // The case that produced every previous bug. The old install renamed this directory aside
        // and then tried to delete it; here nothing goes near it, so there is no operation to fail.
        var root = TempDir();
        var installer = NewInstaller(root);
        installer.Activate("AgilePlanner.Dtos", "1.0.0", RealAssemblyPackage());

        var live = installer.ActiveDirectoryOf("AgilePlanner.Dtos")!;
        new AssemblyLoadContext("activation-test", isCollectible: false)
            .LoadFromAssemblyPath(Path.Combine(live, "AgilePlanner.Dtos.dll"));

        installer.Activate("AgilePlanner.Dtos", "2.0.0", RealAssemblyPackage());

        Assert.Equal(Path.Combine(root, "AgilePlanner.Dtos@2.0.0"), installer.ActiveDirectoryOf("AgilePlanner.Dtos"));
        // Still there, still loadable, never renamed: the running plugin is untouched by an update.
        Assert.True(File.Exists(Path.Combine(live, "AgilePlanner.Dtos.dll")));
    }

    /// <summary>
    /// A package carrying a REAL assembly, so it can actually be loaded and lock its file.
    /// </summary>
    private static byte[] RealAssemblyPackage()
    {
        var source = typeof(AgilePlanner.Dtos.Planner.ProjectDto).Assembly.Location;
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = archive.CreateEntry("plugin/AgilePlanner.Dtos.dll").Open();
            using var file = File.OpenRead(source);
            file.CopyTo(entry);
        }
        return buffer.ToArray();
    }

    // -----------------------------------------------------------------------------------------
    // Failure
    // -----------------------------------------------------------------------------------------

    [Fact]
    public void AFailedInstallLeavesTheLiveVersionUntouched()
    {
        var root = TempDir();
        var installer = NewInstaller(root);
        installer.Activate("AgilePlanner.Plugins.Example", "2.1.0", Package("AgilePlanner.Plugins.Example", "works"));
        var live = installer.ActiveDirectoryOf("AgilePlanner.Plugins.Example");

        Assert.ThrowsAny<Exception>(
            () => installer.Activate("AgilePlanner.Plugins.Example", "2.2.0", NotAPluginPackage()));

        // The pointer never moved, so the plugin is exactly what it was. No rollback ran, because
        // there was nothing to roll back - which is the difference from the previous design, where
        // a failure here could and did delete the working copy.
        Assert.Equal(live, installer.ActiveDirectoryOf("AgilePlanner.Plugins.Example"));
        Assert.Equal("works", File.ReadAllText(
            Path.Combine(live!, "AgilePlanner.Plugins.Example.dll")));
    }

    [Fact]
    public void APackageMissingItsEntryAssemblyIsNeverActivated()
    {
        // The completeness check the `.installing` suffix was reaching for. A package that unpacks
        // fine but contains nothing the loader can use must not become live: it would present as an
        // installed plugin that silently never loads.
        var root = TempDir();
        var installer = NewInstaller(root);

        Assert.ThrowsAny<Exception>(
            () => installer.Activate("AgilePlanner.Plugins.Example", "1.0.0", Package("SomethingElse")));

        Assert.Null(installer.ActiveDirectoryOf("AgilePlanner.Plugins.Example"));
    }

    [Fact]
    public void ARetriedInstallNeverWritesIntoTheDirectoryAFailedOneLeft()
    {
        // Merging into a half-written directory would produce a mixture of two versions that passes
        // every check. A fresh name each time makes that impossible without deleting anything -
        // which matters because the leftover may hold loaded assemblies.
        var root = TempDir();
        var installer = NewInstaller(root);

        Assert.ThrowsAny<Exception>(
            () => installer.Activate("AgilePlanner.Plugins.Example", "2.2.0", NotAPluginPackage()));
        installer.Activate("AgilePlanner.Plugins.Example", "2.2.0", Package("AgilePlanner.Plugins.Example"));

        var active = installer.ActiveDirectoryOf("AgilePlanner.Plugins.Example")!;
        Assert.Equal(Path.Combine(root, "AgilePlanner.Plugins.Example@2.2.0+2"), active);
        Assert.True(File.Exists(Path.Combine(active, "AgilePlanner.Plugins.Example.dll")));
    }

    // -----------------------------------------------------------------------------------------
    // Adoption and collection
    // -----------------------------------------------------------------------------------------

    [Fact]
    public void AFlatDirectoryFromTheOldLayoutIsAdoptedWithoutBeingMoved()
    {
        // Migration is nothing, and this is why: the pointer stores a directory NAME, so a
        // directory from the previous layout is referenced exactly where it already sits.
        var root = TempDir();
        var legacy = Path.Combine(root, "AgilePlanner.Plugins.Example");
        Directory.CreateDirectory(legacy);
        File.WriteAllText(Path.Combine(legacy, "AgilePlanner.Plugins.Example.dll"), "shipped");

        var installer = NewInstaller(root);

        Assert.Equal(legacy, installer.ActiveDirectoryOf("AgilePlanner.Plugins.Example"));
        Assert.True(Directory.Exists(legacy));
    }

    [Fact]
    public void TheFirstInstallAfterUpgradingKeepsEveryOtherPluginInstalled()
    {
        // The scenario a real machine upgrades through: several plugins in the old flat layout and
        // no pointer file yet. The first install WRITES that file, and if it wrote only the plugin
        // being installed, every other plugin would become unreferenced - invisible to the loader
        // and deleted by the next garbage collection. This is the one way this design could take
        // out a working system, so it is pinned.
        var root = TempDir();
        foreach (var id in new[] { "Alpha", "Beta", "Gamma" })
        {
            var legacy = Path.Combine(root, id);
            Directory.CreateDirectory(legacy);
            File.WriteAllText(Path.Combine(legacy, id + ".dll"), "shipped");
        }

        var installer = NewInstaller(root);
        installer.Activate("Beta", "2.0.0", Package("Beta"));

        Assert.Equal(
            ["Alpha", "Beta", "Gamma"],
            installer.InstalledPackageIds().OrderBy(id => id));

        installer.CollectGarbage();

        Assert.True(Directory.Exists(Path.Combine(root, "Alpha")));
        Assert.True(Directory.Exists(Path.Combine(root, "Gamma")));
        // Beta's old directory is RETAINED as the previous version, not collected.
        Assert.True(Directory.Exists(Path.Combine(root, "Beta")));
        Assert.Equal(Path.Combine(root, "Beta@2.0.0"), installer.ActiveDirectoryOf("Beta"));
    }

    [Fact]
    public void CollectingWithNoPointerFileDeletesNothing()
    {
        // A synthesised state is a guess about what is live, and deleting on a guess collects a
        // working plugin. Absent file means collect nothing - the safe direction to be wrong in.
        var root = TempDir();
        var legacy = Path.Combine(root, "AgilePlanner.Plugins.Example");
        Directory.CreateDirectory(legacy);
        File.WriteAllText(Path.Combine(legacy, "AgilePlanner.Plugins.Example.dll"), "shipped");
        Directory.CreateDirectory(Path.Combine(root, "something-else"));

        NewInstaller(root).CollectGarbage();

        Assert.True(Directory.Exists(legacy));
        Assert.True(Directory.Exists(Path.Combine(root, "something-else")));
    }

    [Fact]
    public void CollectingRemovesWhatAnUninstallUnreferenced()
    {
        var root = TempDir();
        var installer = NewInstaller(root);
        installer.Activate("AgilePlanner.Plugins.Example", "2.2.0", Package("AgilePlanner.Plugins.Example"));
        var directory = installer.ActiveDirectoryOf("AgilePlanner.Plugins.Example")!;

        installer.Uninstall("AgilePlanner.Plugins.Example");
        Assert.True(Directory.Exists(directory)); // uninstall deletes nothing

        installer.CollectGarbage();

        Assert.False(Directory.Exists(directory));
    }

    [Fact]
    public void AnUnreadablePointerFileDoesNotTakeTheApiDownOrDeleteAnything()
    {
        var root = TempDir();
        var legacy = Path.Combine(root, "AgilePlanner.Plugins.Example");
        Directory.CreateDirectory(legacy);
        File.WriteAllText(Path.Combine(legacy, "AgilePlanner.Plugins.Example.dll"), "shipped");
        File.WriteAllText(PluginState.PathIn(root), "{ this is not json");

        var installer = NewInstaller(root);
        installer.CollectGarbage();

        // Falls back to what is on disk rather than throwing: a malformed 200-byte file must not
        // cost the API its plugins, let alone its startup.
        Assert.Equal(legacy, installer.ActiveDirectoryOf("AgilePlanner.Plugins.Example"));
        Assert.True(Directory.Exists(legacy));
    }
}
