using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// The entry point of an AgilePlanner plugin assembly. At startup the host scans its plugins
/// directory, instantiates every <see cref="IAgilePlannerPlugin"/> it finds, and calls
/// <see cref="ConfigureServices"/> - register your <see cref="IResourceProvider"/>s (and any
/// supporting services, options bindings, or HTTP clients) there. No other integration step
/// exists or is needed.
/// </summary>
public interface IAgilePlannerPlugin
{
    /// <summary>
    /// Display name, used in startup logs.
    /// </summary>
    string Name { get; }

    void ConfigureServices(IServiceCollection services, IConfiguration configuration);
}
