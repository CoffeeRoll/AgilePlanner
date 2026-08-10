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

/// <summary>The core services a plugin operation reaches through. Grouped so the areas below don't
/// each carry a nine-argument constructor.</summary>
public sealed class PluginDataDependencies(
    ICardService cards,
    ICommentService comments,
    ISprintService sprints,
    IProjectMemberService members,
    OwningProjectResolver owners,
    PluginAuthorizer authorizer,
#pragma warning disable CS0618 // The unauthorized graph seam: reached only from behind an authorizer.
    IResourceGraph graph,
#pragma warning restore CS0618
    ApplicationDbContext db,
    ILogger<PluginDataService> logger)
{
    public ICardService Cards { get; } = cards;
    public ICommentService Comments { get; } = comments;
    public ISprintService Sprints { get; } = sprints;
    public IProjectMemberService Members { get; } = members;
    public OwningProjectResolver Owners { get; } = owners;
    public PluginAuthorizer Authorizer { get; } = authorizer;

#pragma warning disable CS0618
    public IResourceGraph Graph { get; } = graph;
#pragma warning restore CS0618

    public ApplicationDbContext Db { get; } = db;
    public ILogger Logger { get; } = logger;
}
