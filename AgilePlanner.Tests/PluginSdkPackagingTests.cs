using AgilePlanner.PluginSdk;
using System;
using System.Linq;

namespace AgilePlanner.Tests;

/// <summary>
/// The shape of what a plugin has to depend on (Specs/DtoContractPackaging.md).
/// </summary>
/// <remarks>
/// These assert a PACKAGING property, which nothing else can. The split exists so a plugin that
/// owns no tables does not restore the EF stack - and the way that erodes is somebody adding a
/// PackageReference to the contract project to fix a compile error, which builds cleanly and
/// quietly puts EF back into every plugin's dependency graph. Three of the five plugins here own
/// no tables, so the cost lands on the majority.
/// </remarks>
public class PluginSdkPackagingTests
{
    private static string[] ReferencesOf(Type type) =>
        type.Assembly.GetReferencedAssemblies().Select(a => a.Name ?? "").ToArray();

    [Fact]
    public void TheContractCarriesNoDatabaseDependency()
    {
        var referenced = ReferencesOf(typeof(IAgilePlannerPlugin));

        Assert.DoesNotContain(referenced, name =>
            name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) ||
            name.StartsWith("Npgsql", StringComparison.Ordinal));
    }

    [Fact]
    public void TheContractStillCarriesTheWireDtos()
    {
        // The other half of the decision: AgilePlanner.Dtos stays a dependency and ships as its
        // own package, because plugins want the app's wire shape (Planning Poker passes a whole
        // CardDto to its frontend). Guards against "reduce the SDK's dependencies" going too far.
        Assert.Contains("AgilePlanner.Dtos", ReferencesOf(typeof(IAgilePlannerPlugin)));
    }

    [Fact]
    public void TheDataHelpersAreWhereTheDatabaseDependencyLives()
    {
        // Guards the guard: if PluginDatabase were somehow back in the contract assembly, the
        // first test could pass by the helpers having vanished rather than moved.
        var dataAssembly = typeof(PluginDatabase).Assembly;
        Assert.Equal("AgilePlanner.PluginSdk.Data", dataAssembly.GetName().Name);

        Assert.Contains(
            dataAssembly.GetReferencedAssemblies().Select(a => a.Name),
            name => name!.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
    }

    [Fact]
    public void BothHalvesOfTheSdkShipTheSameVersion()
    {
        // They are one contract split for dependency reasons, not two things that evolve
        // separately, and PluginContractVersions gates them independently - so versions that
        // drift would start refusing plugins for a difference that means nothing.
        Assert.Equal(
            typeof(IAgilePlannerPlugin).Assembly.GetName().Version,
            typeof(PluginDatabase).Assembly.GetName().Version);
    }
}
