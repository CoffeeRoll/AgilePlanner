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

/// <summary>Comments on work items; the owning project is the work item's.</summary>
internal sealed class CommentData(PluginCallContext _ctx) : ICommentData
{
    public async Task<IReadOnlyList<CardCommentDto>?> GetForWorkItemAsync(long cardId, CancellationToken ct)
    {
        var projectId = await _ctx.Owners.OfWorkItemAsync(cardId);
        if (projectId is null)
        {
            return null;
        }
        // Reading an item's comments is reading the item - no separate read capability to grant.
        await _ctx.AuthorizeAsync(PluginCapabilities.WorkItemsRead, projectId.Value, isWrite: false, ct);
        return await _ctx.Comments.GetByCardAsync(cardId);
    }

    public async Task<CardCommentDto?> AddAsync(long cardId, string body, CancellationToken ct)
    {
        var projectId = await _ctx.Owners.OfWorkItemAsync(cardId);
        if (projectId is null)
        {
            return null;
        }
        await _ctx.AuthorizeAsync(PluginCapabilities.CommentsWrite, projectId.Value, isWrite: true, ct);

        return await _ctx.WriteAsync(() => _ctx.Comments.AddAsync(
            new CreateCommentDto { CardId = cardId, Body = body }, _ctx.AuthorName));
    }
}
