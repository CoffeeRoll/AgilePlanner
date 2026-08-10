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

/// <summary>Sprint reads, and moving work items between sprints.</summary>
internal sealed class SprintData(PluginCallContext _ctx) : ISprintData
{
    public async Task<IReadOnlyList<SprintDto>> GetByProjectAsync(long projectId, CancellationToken ct)
    {
        await _ctx.AuthorizeAsync(PluginCapabilities.SprintsRead, projectId, isWrite: false, ct);
        return await _ctx.Sprints.GetByProjectAsync(projectId);
    }

    public async Task<SprintDto?> GetActiveAsync(long projectId, CancellationToken ct)
    {
        await _ctx.AuthorizeAsync(PluginCapabilities.SprintsRead, projectId, isWrite: false, ct);
        return await _ctx.Sprints.GetActiveAsync(projectId);
    }

    public async Task<IReadOnlyList<CardDto>?> GetWorkItemsAsync(long sprintId, CancellationToken ct)
    {
        var projectId = await _ctx.Owners.OfSprintAsync(sprintId);
        if (projectId is null)
        {
            return null;
        }
        // Both, because it is both: listing a sprint and reading its items.
        await _ctx.AuthorizeAsync(PluginCapabilities.SprintsRead, projectId.Value, isWrite: false, ct);
        await _ctx.AuthorizeAsync(PluginCapabilities.WorkItemsRead, projectId.Value, isWrite: false, ct);
        return await _ctx.Cards.GetBySprintAsync(sprintId);
    }

    public async Task<bool> SetWorkItemSprintAsync(long cardId, long? sprintId, CancellationToken ct)
    {
        var projectId = await _ctx.Owners.OfWorkItemAsync(cardId);
        if (projectId is null)
        {
            return false;
        }
        await _ctx.AuthorizeAsync(PluginCapabilities.SprintsWrite, projectId.Value, isWrite: true, ct);

        // A sprint from another project would move the item across a boundary the caller was never
        // authorized for - check the sprint's owner, not just the item's.
        if (sprintId is not null)
        {
            var sprintProjectId = await _ctx.Owners.OfSprintAsync(sprintId.Value);
            if (sprintProjectId != projectId)
            {
                return false;
            }
        }

        return await _ctx.WriteAsync(() => _ctx.Cards.AssignToSprintAsync(cardId, sprintId)) is not null;
    }
}
