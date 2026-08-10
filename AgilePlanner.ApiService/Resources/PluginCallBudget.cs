using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AgilePlanner.Dtos.Resources;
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
/// What one plugin has spent while serving the current request. Shared by every scope and area the
/// plugin obtains, because the ceilings are per plugin per request - not per accessor, which a
/// runaway loop would simply keep minting.
/// </summary>
public sealed class PluginCallBudget
{
    private int _writes;
    private int _depth;

    /// <summary>Claims one write. Throws rather than truncating: a plugin that silently stops
    /// halfway through leaves the data in a state nobody asked for.</summary>
    public void EnterWrite(string pluginName)
    {
        // A write fires lifecycle hooks; a hook that writes fires more. Nesting past the limit is a
        // cycle, and a cycle is a bug - better a clean, logged error than a project rewritten twice.
        if (_depth >= PluginDataLimits.MaxWriteDepth)
        {
            throw new PluginQuotaExceededException(pluginName, "write nesting depth", PluginDataLimits.MaxWriteDepth);
        }
        if (_writes >= PluginDataLimits.MaxWritesPerRequest)
        {
            throw new PluginQuotaExceededException(pluginName, "writes per request", PluginDataLimits.MaxWritesPerRequest);
        }
        _depth++;
        _writes++;
    }

    public void ExitWrite() => _depth--;
}
