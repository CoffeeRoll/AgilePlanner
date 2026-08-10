using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

public sealed class PluginEnablementAdapter(PluginGate _gate) : IPluginEnablement
{
    public bool IsEnabledForProject(string pluginName, long projectId)
        => _gate.IsPluginEnabledForProject(pluginName, projectId);
}
