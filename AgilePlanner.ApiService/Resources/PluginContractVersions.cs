using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Refuses plugins built against a contract this host does not provide
/// (Specs/PluginPublishing.md, "Compatibility gates on both tiers").
///
/// <para>
/// The gap this closes only exists BECAUSE of how plugins are isolated.
/// <see cref="PluginLoadContext"/> deliberately defers the SDK, the DTOs and the data stack to the
/// host, so contract types unify across the load boundary instead of becoming two distinct types
/// with the same name. The cost is that the version a plugin compiled against is silently ignored:
/// the host's copy always wins. A plugin built against a newer SDK loads perfectly and then throws
/// <c>MissingMethodException</c> in the middle of a request, in someone else's deployment, with
/// nothing pointing at the real cause.
/// </para>
///
/// <para>
/// No new metadata is needed for this. Every assembly records the version of each assembly it was
/// compiled against, so the answer is already in the plugin's own reference table - and it is what
/// the compiler wrote, not something the plugin author maintains and can forget.
/// </para>
/// </summary>
public static class PluginContractVersions
{
    /// <summary>
    /// The assemblies where skew is silent: exactly the ones <see cref="PluginLoadContext"/>
    /// resolves from the host rather than from the plugin's folder.
    ///
    /// Framework assemblies (Microsoft.*, System.*) are deferred too but deliberately not listed.
    /// The runtime has its own binding and roll-forward rules for those, and gating them here
    /// would reject plugins over patch differences the framework handles correctly.
    /// </summary>
    public static readonly string[] Gated =
    [
        "AgilePlanner.PluginSdk",
        // The data helpers, split out of the SDK so plugins that own no tables do not carry EF
        // Core (Specs/DtoContractPackaging.md). Versioned in lockstep with the SDK and deferred to
        // the host the same way, so skew here is just as silent.
        "AgilePlanner.PluginSdk.Data",
        "AgilePlanner.Dtos",
        // The data stack. A plugin owning tables compiles against EF Core and Npgsql to build its
        // model, and both resolve from the host at runtime so DbContext and provider types unify -
        // the same trade, and the same silent failure.
        "Microsoft.EntityFrameworkCore",
        "Microsoft.EntityFrameworkCore.Relational",
        "Npgsql.EntityFrameworkCore.PostgreSQL",
        "Npgsql",
    ];

    /// <summary>
    /// Why this plugin cannot be loaded, or null when it can.
    /// </summary>
    /// <param name="referenced">What the plugin assembly was compiled against.</param>
    /// <param name="hostVersion">The host's version of an assembly, or null if it has none.</param>
    public static string? FindSkew(
        IEnumerable<AssemblyName> referenced, Func<string, Version?> hostVersion)
    {
        foreach (var reference in referenced)
        {
            var name = reference.Name;
            if (name is null || !Gated.Contains(name, StringComparer.Ordinal))
            {
                continue;
            }

            var wanted = reference.Version;
            var have = hostVersion(name);
            // No version recorded, or the host does not carry this assembly at all. The latter is
            // not skew - it means the plugin brings its own copy, which the load context allows
            // for anything it does not defer, and which fails loudly by itself if it cannot.
            if (wanted is null || have is null)
            {
                continue;
            }

            // A different major is a declared breaking change in either direction: the host may
            // have removed what the plugin uses, or never had it.
            if (wanted.Major != have.Major)
            {
                return $"needs {name} {wanted} but this host provides {have}";
            }

            // Same major, plugin newer: minors are additive, so the plugin may call something
            // added after this host was built. The reverse is fine and is the normal case for a
            // plugin that has not been rebuilt in a while.
            if (wanted > have)
            {
                return $"was built against {name} {wanted}, newer than this host's {have}";
            }
        }

        return null;
    }

    /// <summary>
    /// The version of an assembly as the HOST has it, or null if the host has no such
    /// assembly. Prefers what is already loaded, so the answer is the copy a plugin would actually
    /// bind to rather than whatever happens to be resolvable from disk.
    /// </summary>
    public static Version? HostVersionOf(string assemblyName)
    {
        var loaded = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(a => string.Equals(a.GetName().Name, assemblyName, StringComparison.Ordinal));
        if (loaded is not null)
        {
            return loaded.GetName().Version;
        }

        try
        {
            return Assembly.Load(new AssemblyName(assemblyName)).GetName().Version;
        }
        catch
        {
            return null; // the host genuinely does not have it
        }
    }
}
