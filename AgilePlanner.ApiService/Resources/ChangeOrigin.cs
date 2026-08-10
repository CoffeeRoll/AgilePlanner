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

/// <summary>The change in flight, as lifecycle hooks and field contributors see it. Reads the same
/// actor the audit trail records, so what a hook sees and what the trail says can't drift.</summary>
public sealed class ChangeOrigin(ApplicationDbContext _db) : IChangeOrigin
{
    public string? PluginName => _db.AuditActor.PluginName;

    public string? UserName =>
        _db.AuditActor.Source == AuditSource.System ? null : _db.AuditActor.UserId;
}
