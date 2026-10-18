using System.Collections.Generic;
using System.Linq;
using AgilePlanner.PluginSdk;
using System.Reflection;
using System.Threading;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// A plugin assembly the loader brought in at startup.
/// </summary>
public sealed record LoadedPlugin(
    string Name,
    Assembly Assembly,
    string Directory,
    PluginCapabilityManifest? Capabilities = null,
    PluginSettingsSchema? Settings = null)
{
    public string AssemblyName => Assembly.GetName().Name ?? "";

    /// <summary>
    /// Where the plugin was installed from. A plugin is one install unit, so its
    /// frontend bundle ships in <c>web/</c> beside the assembly rather than in a second place
    /// the deployment would have to keep in step (Specs/FrontendPlugins.md).
    /// </summary>
    public string Directory { get; init; } = Directory;

    /// <summary>
    /// What this plugin asks of core data, or null when it asks for nothing. The manifest
    /// is the CEILING for grants: a capability that was never declared can never be granted, even
    /// if a stale row says otherwise (Specs/PluginDataAccess.md section C).
    /// </summary>
    public PluginCapabilityManifest? Capabilities { get; init; } = Capabilities;

    /// <summary>
    /// What this plugin can be configured with, or null when it declares nothing. The
    /// schema is what core renders a form from and what resolution validates against, so a plugin
    /// with no declaration simply has no settings - not an empty free-for-all.
    /// </summary>
    public PluginSettingsSchema? Settings { get; init; } = Settings;
}

/// <summary>
/// The set of plugins loaded at startup. Populated by the <see cref="PluginLoader"/> and used
/// to map service instances back to their plugin (for the system-settings enable/disable gate)
/// and to list plugins on the System page. Static because plugin loading itself is a one-time,
/// pre-DI startup step.
/// </summary>
public static class PluginCatalog
{
    // Replaced whole on each registration rather than added to, so whoever is enumerating it keeps
    // the list they started with. Registering is a startup step in the app; in the tests it runs
    // while other tests read the list, and a read must not fail because of it.
    private static LoadedPlugin[] _plugins = [];
    private static readonly object _registering = new();

    public static IReadOnlyList<LoadedPlugin> Plugins => Volatile.Read(ref _plugins);

    public static void Register(
        string name,
        Assembly assembly,
        string directory,
        PluginCapabilityManifest? capabilities = null,
        PluginSettingsSchema? settings = null)
    {
        lock (_registering)
        {
            if (!_plugins.Any(p => p.Assembly == assembly && p.Name == name))
            {
                Volatile.Write(ref _plugins, [.. _plugins, new LoadedPlugin(name, assembly, directory, capabilities, settings)]);
            }
        }
    }

    /// <summary>
    /// The plugin a service instance came from; null for host (built-in) types.
    /// </summary>
    public static LoadedPlugin? FindByAssembly(Assembly assembly)
        => Plugins.FirstOrDefault(p => p.Assembly == assembly);

    public static LoadedPlugin? FindByName(string name)
        => Plugins.FirstOrDefault(p => string.Equals(p.Name, name, System.StringComparison.OrdinalIgnoreCase));
}
