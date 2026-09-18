using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// SDK-visible view of <see cref="PluginGate"/> for plugin-side gating (e.g. a plugin's
/// own Run endpoint honoring its enable/disable switch).
/// </summary>
public sealed class PluginGateAdapter(PluginGate _gate) : IPluginGate
{
    public bool IsEnabledForProject(object service, long projectId)
        => _gate.IsEnabledForProject(service, projectId);
}
