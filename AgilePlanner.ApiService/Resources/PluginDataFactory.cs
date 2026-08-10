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

/// <summary>Mints per-plugin data accessors. Registered once by the host; the SDK's
/// <c>AddPluginData&lt;TPlugin&gt;</c> resolves it and binds the plugin's identity.</summary>
public sealed class PluginDataFactory(PluginDataDependencies _deps) : IPluginDataFactory
{
    public IPluginData For(PluginIdentity identity) => new PluginDataService(identity, _deps);
}
