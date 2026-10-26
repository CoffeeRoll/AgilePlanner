using AgilePlanner.ApiService.Controllers;
using AgilePlanner.ApiService.Resources;

using Liveness = AgilePlanner.ApiService.Controllers.PluginInstallController.PluginLiveness;

namespace AgilePlanner.Tests;

/// <summary>
/// "Does this plugin need a restart to take effect?" - the rule behind the banner on the Plugins
/// page (Specs/LivePluginLoading.md).
/// </summary>
/// <remarks>
/// The rule is simple; feeding it is not. A loaded set built from DIRECTORY names never matches,
/// because those are <c>&lt;id&gt;@&lt;version&gt;</c> (Specs/PluginActivation.md) rather than the
/// package id, so every installed plugin reads as not-loaded and the banner is permanently on.
///
/// That is why the rule takes package ids in a named record instead of reading them itself, and
/// why the last test here pins the difference between the two.
/// </remarks>
public class PluginPendingRestartTests
{
    // -----------------------------------------------------------------------------------------
    // The rule
    // -----------------------------------------------------------------------------------------

    [Fact]
    public void APluginLoadedAtTheVersionOnDiskIsNotPending()
    {
        var pending = PluginInstallController.PendingRestart([
            new Liveness("AgilePlanner.Plugins.Jenkins", Loaded: true, OnDiskVersion: "1.2.0", LoadedVersion: "1.2.0"),
        ]);

        Assert.Empty(pending);
    }

    [Fact]
    public void AFreshlyInstalledPluginIsPendingUntilItLoads()
    {
        var pending = PluginInstallController.PendingRestart([
            new Liveness("AgilePlanner.Plugins.Jenkins", Loaded: false, OnDiskVersion: "1.2.0", LoadedVersion: null),
        ]);

        Assert.Equal(["AgilePlanner.Plugins.Jenkins"], pending);
    }

    /// <summary>
    /// The case the pointer design created: an update writes BESIDE the running copy, so the plugin
    /// is still loaded and only the version gives away that the new one is not live yet.
    /// </summary>
    [Fact]
    public void APluginLoadedAtAnOlderVersionThanDiskIsPending()
    {
        var pending = PluginInstallController.PendingRestart([
            new Liveness("AgilePlanner.Plugins.Jenkins", Loaded: true, OnDiskVersion: "2.0.0", LoadedVersion: "1.2.0"),
        ]);

        Assert.Equal(["AgilePlanner.Plugins.Jenkins"], pending);
    }

    /// <summary>
    /// Installed, loaded, and neither version readable - the dll is missing or unreadable. Equal
    /// nulls, so it is NOT reported: the banner says "restart to apply", which would be a lie about
    /// a plugin that is already running and whose version simply could not be read.
    /// </summary>
    [Fact]
    public void AnUnreadableVersionOnBothSidesIsNotPending()
    {
        var pending = PluginInstallController.PendingRestart([
            new Liveness("AgilePlanner.Plugins.Jenkins", Loaded: true, OnDiskVersion: null, LoadedVersion: null),
        ]);

        Assert.Empty(pending);
    }

    [Fact]
    public void OnlyTheAffectedPluginsAreReported()
    {
        var pending = PluginInstallController.PendingRestart([
            new Liveness("A", Loaded: true, OnDiskVersion: "1.0.0", LoadedVersion: "1.0.0"),
            new Liveness("B", Loaded: false, OnDiskVersion: "1.0.0", LoadedVersion: null),
            new Liveness("C", Loaded: true, OnDiskVersion: "2.0.0", LoadedVersion: "1.0.0"),
        ]);

        Assert.Equal(["B", "C"], pending);
    }

    [Fact]
    public void NothingInstalledIsNothingPending()
    {
        Assert.Empty(PluginInstallController.PendingRestart([]));
    }

    // -----------------------------------------------------------------------------------------
    // Package ids, not directory names
    // -----------------------------------------------------------------------------------------

    /// <summary>
    /// A loaded plugin, in a directory named the way activation names them.
    /// </summary>
    private static LoadedPlugin InVersionedDirectory(string version)
    {
        // A REAL assembly, so AssemblyName is whatever the runtime actually reports rather than
        // something this test decided.
        var assembly = typeof(PluginPendingRestartTests).Assembly;
        return new LoadedPlugin(
            Name: "Example",
            Assembly: assembly,
            Directory: Path.Combine("/plugins", $"{assembly.GetName().Name}@{version}"));
    }

    /// <summary>
    /// A loaded plugin's package id is its ASSEMBLY name. Its directory name is not, and has not
    /// been since directories started carrying versions.
    /// </summary>
    /// <remarks>
    /// The whole defect in one assertion. Both strings are right there on <see cref="LoadedPlugin"/>
    /// and only one of them is a package id, which is what made reaching for the wrong one easy and
    /// invisible - the result is still a plausible-looking identifier, just one that matches
    /// nothing.
    /// </remarks>
    [Fact]
    public void ThePackageIdOfALoadedPluginIsItsAssemblyNameNotItsDirectory()
    {
        var loaded = InVersionedDirectory("1.2.0");

        Assert.Equal(typeof(PluginPendingRestartTests).Assembly.GetName().Name, loaded.AssemblyName);
        Assert.NotEqual(loaded.AssemblyName, Path.GetFileName(loaded.Directory));
    }

    /// <summary>
    /// The guard on the source. Using the directory name as the source fails here, which the rule
    /// tests above would not catch - they take package ids as given, and the mistake is in
    /// deciding what a package id is.
    /// </summary>
    [Fact]
    public void LoadedPackageIdsAreIdsNotDirectoryNames()
    {
        var loaded = InVersionedDirectory("1.2.0");

        var ids = PluginInstallController.LoadedPackageIds([loaded]);

        Assert.Equal([loaded.AssemblyName], ids);
        Assert.DoesNotContain(Path.GetFileName(loaded.Directory), ids);
    }

    /// <summary>
    /// And the consequence, end to end: a plugin loaded from `<c>&lt;id&gt;@&lt;version&gt;</c>` at
    /// the version on disk is not pending. This is the reported symptom - a restart banner that
    /// never cleared - expressed as a test.
    /// </summary>
    [Fact]
    public void APluginLoadedFromAVersionedDirectoryDoesNotAskForARestartForever()
    {
        var loaded = InVersionedDirectory("1.2.0");
        var loadedIds = PluginInstallController.LoadedPackageIds([loaded]);

        // What the controller builds for each id the pointer reports as installed.
        var pending = PluginInstallController.PendingRestart([
            new Liveness(
                PackageId: loaded.AssemblyName,
                Loaded: loadedIds.Contains(loaded.AssemblyName),
                OnDiskVersion: "1.2.0",
                LoadedVersion: "1.2.0"),
        ]);

        Assert.Empty(pending);
    }
}
