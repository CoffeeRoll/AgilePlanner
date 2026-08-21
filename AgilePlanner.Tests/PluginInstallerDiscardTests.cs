using AgilePlanner.ApiService.Resources;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using System.Runtime.Loader;

namespace AgilePlanner.Tests;

/// <summary>
/// Getting rid of a directory whose assemblies this process may still have loaded.
/// </summary>
/// <remarks>
/// This used to be the heart of installing: the update renamed the outgoing version aside and then
/// deleted it, and every step needed its own recovery. It is now used in ONE place - garbage
/// collection at startup (Specs/PluginActivation.md), where nothing is loaded and the delete simply
/// works. The rename-aside path survives for the case where something holds a file anyway, because
/// a leftover directory should never fail a startup.
///
/// The install-time behaviour these tests once covered now lives in <see cref="PluginActivationTests"/>,
/// where the guarantee is structural rather than a matter of recovering well.
/// </remarks>
public class PluginInstallerDiscardTests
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
        var dir = Path.Combine(Path.GetTempPath(), "agp-discard-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void ADirectoryNothingHoldsIsDeleted()
    {
        var root = TempDir();
        var target = Path.Combine(root, "AgilePlanner.Plugins.Example@1.0.0");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "AgilePlanner.Plugins.Example.dll"), "not really an assembly");

        NewInstaller(root).Discard(target);

        Assert.False(Directory.Exists(target));
        Assert.Empty(Directory.GetDirectories(root));
    }

    /// <summary>
    /// Creates a plugin directory and LOADS the assembly in it, exactly as the plugin loader does.
    /// </summary>
    /// <remarks>
    /// A real load, not a simulation of one, because nothing else reproduces the behaviour. Measured
    /// on .NET 10 / Windows against a genuinely loaded assembly:
    ///
    ///   Directory.Delete -> UnauthorizedAccessException     Directory.Move -> OK
    ///
    /// That asymmetry is the basis of the rename-aside fallback, and it is not reproducible with an
    /// exclusive <c>FileStream</c> (which blocks the rename too) or a <c>MemoryMappedFile</c> opened
    /// over a share-delete handle (which permits the delete). Both were tried here first and produced
    /// tests that failed against correct code.
    /// </remarks>
    private static void CreateLoadedPlugin(string path)
    {
        Directory.CreateDirectory(path);
        var source = typeof(AgilePlanner.Dtos.Planner.ProjectDto).Assembly.Location;
        var copy = Path.Combine(path, Path.GetFileName(source));
        File.Copy(source, copy, overwrite: true);
        new AssemblyLoadContext($"discard-test-{Guid.NewGuid():N}", isCollectible: false)
            .LoadFromAssemblyPath(copy);
    }

    [Fact]
    public void ADirectoryHoldingALoadedAssemblyIsMovedAsideRatherThanFailing()
    {
        var root = TempDir();
        var target = Path.Combine(root, "AgilePlanner.Plugins.Example@1.0.0");
        CreateLoadedPlugin(target);

        NewInstaller(root).Discard(target);

        // The path is free and nothing was thrown. Holds on Linux too, where the delete simply
        // succeeds with the assembly still loaded.
        Assert.False(Directory.Exists(target));
    }

    [Fact]
    public void TwoDiscardsInOneSessionDoNotCollide()
    {
        // Without the timestamp the rename target already existed and the second discard had
        // nowhere to go.
        var root = TempDir();
        var installer = NewInstaller(root);
        var target = Path.Combine(root, "AgilePlanner.Plugins.Example@1.0.0");

        CreateLoadedPlugin(target);
        installer.Discard(target);
        Assert.False(Directory.Exists(target));

        CreateLoadedPlugin(target);
        installer.Discard(target);
        Assert.False(Directory.Exists(target));
    }

    [Fact]
    public void DiscardingSomethingThatIsNotThereIsFine()
    {
        var root = TempDir();
        NewInstaller(root).Discard(Path.Combine(root, "never-existed"));
    }
}
