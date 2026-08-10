using AgilePlanner.PluginSdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Per-plugin load context: resolves the plugin's own dependencies from its folder (via its
/// deps.json), while contract and framework assemblies defer to the host so types unify.
/// </summary>
internal sealed class PluginLoadContext(string pluginPath)
    : AssemblyLoadContext(Path.GetFileNameWithoutExtension(pluginPath))
{
    private readonly AssemblyDependencyResolver _resolver = new(pluginPath);

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        // The SDK, the framework (Microsoft.*/System.*), and the shared data stack must come from
        // the host's context - a plugin-local copy would create distinct Type identities and break
        // casts. EF Core is Microsoft.* (already covered); Npgsql* is the Npgsql driver + its EF
        // provider, which a data-owning plugin references so `dotnet ef` can build its model, but
        // which must resolve from the host at runtime so DbContext/provider types unify.
        if (assemblyName.Name is "AgilePlanner.PluginSdk" or "AgilePlanner.PluginSdk.Data"
                or "AgilePlanner.Dtos" ||
            assemblyName.Name!.StartsWith("Microsoft.", StringComparison.Ordinal) ||
            assemblyName.Name.StartsWith("System.", StringComparison.Ordinal) ||
            assemblyName.Name.StartsWith("Npgsql", StringComparison.Ordinal))
        {
            return null;
        }

        var path = _resolver.ResolveAssemblyToPath(assemblyName);
        return path is null ? null : LoadFromAssemblyPath(path);
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        var path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        return path is null ? IntPtr.Zero : LoadUnmanagedDllFromPath(path);
    }
}
