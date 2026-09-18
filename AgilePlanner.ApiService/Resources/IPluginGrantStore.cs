using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// The capability grants and system-actor opt-ins an administrator has made.
/// </summary>
/// <remarks>
/// Implemented by <see cref="PluginGrantStore"/>: system-tier approval in SystemSettings,
/// per-project narrowing and the system-actor opt-in in Project.PluginConfig.
/// </remarks>
public interface IPluginGrantStore
{
    /// <summary>
    /// Whether this plugin may use the capability in this project.
    /// </summary>
    Task<bool> HasCapabilityAsync(string pluginName, long projectId, string capability, CancellationToken ct);

    /// <summary>
    /// Whether this PROJECT has opted in to letting the plugin act with no user present.
    /// Default off - see D1/D2.
    /// </summary>
    Task<bool> IsSystemActorAllowedAsync(string pluginName, long projectId, CancellationToken ct);
}
