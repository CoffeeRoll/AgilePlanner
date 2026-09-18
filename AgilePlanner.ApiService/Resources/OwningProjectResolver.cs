using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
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
/// Resolves the OWNING project of a record - the authority boundary for every plugin operation
/// (Specs/PluginDataAccess.md section B). Deliberately TOTAL: a record whose owner cannot be resolved is
/// reported as unknown and the caller denies, never default-allows.
/// </summary>
public sealed class OwningProjectResolver(
    ICardService _cards,
    ICommentService _comments,
    ISprintService _sprints,
    IResourceRepository _resources)
{
    /// <summary>
    /// The project that owns the work item, or null when it does not exist.
    /// </summary>
    public Task<long?> OfWorkItemAsync(long cardId) => _cards.GetProjectIdAsync(cardId);

    /// <summary>
    /// The project that owns the graph reference, or null when it does not exist.
    /// </summary>
    public async Task<long?> OfResourceRefAsync(long refId)
        => (await _resources.GetRefByIdAsync(refId))?.ProjectId;

    /// <summary>
    /// A comment belongs to its work item, which belongs to a project.
    /// </summary>
    public async Task<long?> OfCommentAsync(long commentId)
    {
        var cardId = await _comments.GetCardIdAsync(commentId);
        return cardId is null ? null : await _cards.GetProjectIdAsync(cardId.Value);
    }

    /// <summary>
    /// The project that owns the sprint, or null when it does not exist.
    /// </summary>
    public async Task<long?> OfSprintAsync(long sprintId) => (await _sprints.GetDtoAsync(sprintId))?.ProjectId;
}
