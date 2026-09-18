using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// The host's handle for one loaded plugin - the key its grants are stored under and the actor
/// recorded against everything it does.
/// </summary>
/// <remarks>
/// <b>Only the host can create one.</b> If a plugin could mint its own identity (or pass its name as
/// a string), it could borrow another plugin's grants, and the whole permission model in
/// Specs/PluginDataAccess.md would rest on self-declaration. The constructor is internal and the
/// loader supplies the instance, so a plugin can only ever hand back the identity it was given.
/// </remarks>
public sealed class PluginIdentity
{
    internal PluginIdentity(string name, string assemblyName)
    {
        Name = name;
        AssemblyName = assemblyName;
    }

    /// <summary>
    /// The plugin's display name - also the key used by the enable/disable switches and
    /// the capability grants.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// The assembly the plugin was loaded from (diagnostics and audit).
    /// </summary>
    public string AssemblyName { get; }

    public override string ToString() => Name;
}

/// <summary>
/// What the loader hands a plugin at startup: the service collection and configuration it has always
/// received, plus its own <see cref="PluginIdentity"/>.
/// </summary>
public sealed class PluginSetupContext
{
    public PluginSetupContext(IServiceCollection services, IConfiguration configuration, PluginIdentity identity)
    {
        Services = services;
        Configuration = configuration;
        Identity = identity;
    }

    /// <summary>
    /// Register the plugin's own services here. This is the host's container, so a registration
    /// that replaces a host service affects the whole application, not just this plugin.
    /// </summary>
    public IServiceCollection Services { get; }

    /// <summary>
    /// The host's configuration, including any provider-specific section the deployment supplies
    /// (for example <c>ResourceProviders__MyTool__BaseUrl</c>).
    /// </summary>
    public IConfiguration Configuration { get; }

    /// <summary>
    /// This plugin's host-issued identity. Pass it to
    /// <see cref="PluginDataRegistration.AddPluginData{TPlugin}"/> to obtain data access.
    /// </summary>
    public PluginIdentity Identity { get; }
}

/// <summary>
/// Optional richer entry point: implement this instead of (well, as well as)
/// <see cref="IAgilePlannerPlugin.ConfigureServices"/> to receive the plugin's identity, which is
/// required for core data access. Plugins that don't need data access can ignore it entirely - the
/// loader falls back to the original method.
/// </summary>
public interface IAgilePlannerPluginWithContext : IAgilePlannerPlugin
{
    /// <summary>
    /// Called by the loader INSTEAD of the two-argument overload when implemented.
    /// </summary>
    void ConfigureServices(PluginSetupContext context);
}
