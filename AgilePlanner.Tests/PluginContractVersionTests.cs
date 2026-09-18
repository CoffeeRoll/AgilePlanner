using AgilePlanner.ApiService.Resources;
using AgilePlanner.PluginSdk;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace AgilePlanner.Tests;

/// <summary>
/// The load-time contract version gate (Specs/PluginPublishing.md).
/// </summary>
/// <remarks>
/// Worth testing precisely because both ways of getting it wrong look the same from a green build:
/// a gate that never fires leaves the silent-skew failure it was written to prevent, and a gate
/// that fires too eagerly refuses working plugins over a patch difference. Neither shows up until
/// a plugin built elsewhere meets a host built here - which is the situation the gate exists for
/// and the one that is hardest to reproduce.
/// </remarks>
public class PluginContractVersionTests
{
    private static AssemblyName Ref(string name, string version) => new(name) { Version = new Version(version) };

    /// <summary>
    /// A host that has every gated assembly at the given version.
    /// </summary>
    private static Func<string, Version?> HostAt(string version) => _ => new Version(version);

    [Fact]
    public void AcceptsAPluginBuiltAgainstThisExactContract()
    {
        var skew = PluginContractVersions.FindSkew(
            [Ref("AgilePlanner.PluginSdk", "1.0.0.0")], HostAt("1.0.0.0"));

        Assert.Null(skew);
    }

    [Fact]
    public void AcceptsAPluginBuiltAgainstAnOlderMinor()
    {
        // The normal case for a plugin that has not been rebuilt lately. Minors are additive, so
        // everything it compiled against is still here.
        var skew = PluginContractVersions.FindSkew(
            [Ref("AgilePlanner.PluginSdk", "1.2.0.0")], HostAt("1.5.0.0"));

        Assert.Null(skew);
    }

    [Fact]
    public void RefusesAPluginBuiltAgainstANewerMinor()
    {
        // The failure this gate exists for: the plugin may call something added after this host
        // was built, and the load context hands it the host's older copy regardless.
        var skew = PluginContractVersions.FindSkew(
            [Ref("AgilePlanner.PluginSdk", "1.5.0.0")], HostAt("1.2.0.0"));

        Assert.NotNull(skew);
        Assert.Contains("AgilePlanner.PluginSdk", skew);
        Assert.Contains("1.5.0.0", skew);
        Assert.Contains("1.2.0.0", skew);
    }

    [Fact]
    public void RefusesAMajorMismatchInEitherDirection()
    {
        Assert.NotNull(PluginContractVersions.FindSkew(
            [Ref("AgilePlanner.PluginSdk", "2.0.0.0")], HostAt("1.0.0.0")));

        // Also downward: a major bump is a declared breaking change, so the host may have removed
        // exactly what this plugin uses.
        Assert.NotNull(PluginContractVersions.FindSkew(
            [Ref("AgilePlanner.PluginSdk", "1.0.0.0")], HostAt("2.0.0.0")));
    }

    [Fact]
    public void GatesTheDataStackAndNotTheFramework()
    {
        // EF Core and Npgsql resolve from the host too, so skew there is just as silent.
        Assert.NotNull(PluginContractVersions.FindSkew(
            [Ref("Microsoft.EntityFrameworkCore", "11.0.0.0")], HostAt("10.0.9.0")));

        // The runtime has its own binding and roll-forward rules for framework assemblies;
        // gating them here would reject plugins the framework loads correctly.
        Assert.Null(PluginContractVersions.FindSkew(
            [Ref("Microsoft.Extensions.Logging.Abstractions", "99.0.0.0")], HostAt("10.0.0.0")));
        Assert.Null(PluginContractVersions.FindSkew(
            [Ref("System.Text.Json", "99.0.0.0")], HostAt("10.0.0.0")));
    }

    [Fact]
    public void IgnoresAssembliesTheHostDoesNotHave()
    {
        // Not skew: the plugin carries its own copy, which is exactly what the load context allows
        // for anything it does not defer to the host.
        var skew = PluginContractVersions.FindSkew(
            [Ref("SomeVendor.Sdk", "3.0.0.0")], _ => null);

        Assert.Null(skew);
    }

    [Fact]
    public void ARealAssemblyOnTheContractPassesAgainstTheRealHost()
    {
        // Guards the guard. Every assertion above uses invented versions, so all of them would
        // still pass if `Gated` named assemblies nothing actually references - and the gate would
        // be inert. This runs it over a real reference table, against this host's real versions.
        //
        // The subject used to be a first-party plugin; those live in their own repository now, so
        // this uses the SDK's data half - a genuine consumer of the gated set, in the same
        // relationship to it a plugin has.
        var referenced = typeof(PluginDatabase).Assembly.GetReferencedAssemblies();

        // At least one GATED name must appear, or this proves nothing. Not AgilePlanner.PluginSdk
        // specifically: the compiler omits a reference whose types are never used, and the data
        // helpers happen not to use any - so naming it would assert something about the compiler
        // rather than about the gate.
        Assert.Contains(referenced, r => PluginContractVersions.Gated.Contains(r.Name));
        Assert.Null(PluginContractVersions.FindSkew(referenced, PluginContractVersions.HostVersionOf));
    }

    [Fact]
    public void EveryGatedNameIsSomethingTheLoadContextDefers()
    {
        // The two lists are the same idea in two places: PluginLoadContext.Load decides what
        // resolves from the host, and this decides where that makes skew invisible. A name here
        // that the load context does not defer would be a check with nothing behind it.
        IEnumerable<string> deferredPrefixes = ["AgilePlanner.PluginSdk", "AgilePlanner.Dtos", "Microsoft.", "System.", "Npgsql"];

        foreach (var gated in PluginContractVersions.Gated)
        {
            Assert.True(
                deferredPrefixes.Any(p => gated.StartsWith(p, StringComparison.Ordinal)),
                $"{gated} is gated but PluginLoadContext does not defer it to the host");
        }
    }
}
