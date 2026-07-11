using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace AgilePlanner.ApiService.Resources;

/// <summary>A plugin assembly the loader brought in at startup.</summary>
public sealed record LoadedPlugin(string Name, Assembly Assembly)
{
    public string AssemblyName => Assembly.GetName().Name ?? "";
}

/// <summary>
/// The set of plugins loaded at startup. Populated by the <see cref="PluginLoader"/> and used
/// to map service instances back to their plugin (for the system-settings enable/disable gate)
/// and to list plugins on the System page. Static because plugin loading itself is a one-time,
/// pre-DI startup step.
/// </summary>
public static class PluginCatalog
{
    private static readonly List<LoadedPlugin> _plugins = [];

    public static IReadOnlyList<LoadedPlugin> Plugins => _plugins;

    public static void Register(string name, Assembly assembly)
    {
        if (!_plugins.Any(p => p.Assembly == assembly && p.Name == name))
        {
            _plugins.Add(new LoadedPlugin(name, assembly));
        }
    }

    /// <summary>The plugin a service instance came from; null for host (built-in) types.</summary>
    public static LoadedPlugin? FindByAssembly(Assembly assembly)
        => _plugins.FirstOrDefault(p => p.Assembly == assembly);

    public static LoadedPlugin? FindByName(string name)
        => _plugins.FirstOrDefault(p => string.Equals(p.Name, name, System.StringComparison.OrdinalIgnoreCase));
}
