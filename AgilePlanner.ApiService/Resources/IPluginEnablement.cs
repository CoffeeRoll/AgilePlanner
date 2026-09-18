using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Whether a plugin is switched on for a project. Narrow interface over
/// <see cref="PluginGate"/> so the authorizer is unit-testable without a DbContext.
/// </summary>
public interface IPluginEnablement
{
    bool IsEnabledForProject(string pluginName, long projectId);
}
