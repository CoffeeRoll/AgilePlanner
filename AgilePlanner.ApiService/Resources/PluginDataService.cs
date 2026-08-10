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

/// <summary>Data access bound to one plugin. Each call must pick an actor, which produces a scope.</summary>
public sealed class PluginDataService(PluginIdentity _identity, PluginDataDependencies _deps) : IPluginData
{
    // One budget per plugin per request, shared by every scope this accessor hands out.
    private readonly PluginCallBudget _budget = new();

    public IPluginDataScope AsUser(ClaimsPrincipal principal)
    {
        // Both facts are recorded: the plugin carried it out, on this person's behalf. Attributing
        // it to only one of them would misrepresent what happened.
        var caller = PluginCaller.User(principal);
        var name = caller.UserName ?? "unknown";
        return new Scope(new PluginCallContext(
            _identity,
            caller,
            AuditActor.PluginForUser(_identity.Name, name),
            name,
            _budget,
            _deps));
    }

    public IPluginDataScope AsPlugin()
        => new Scope(new PluginCallContext(
            _identity,
            PluginCaller.Plugin(),
            AuditActor.PluginAlone(_identity.Name),
            _identity.Name,
            _budget,
            _deps));

    private sealed class Scope(PluginCallContext context) : IPluginDataScope
    {
        public IGraphData Graph { get; } = new GraphData(context);
        public IWorkItemData WorkItems { get; } = new WorkItemData(context);
        public ICommentData Comments { get; } = new CommentData(context);
        public ISprintData Sprints { get; } = new SprintData(context);
    }
}
