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
/// Work-item reads and writes. Every method resolves the item's owning project first: visibility of
/// a record from a program, a public project, or a graph link never confers authority over it.
/// </summary>
/// <remarks>
/// Writes go through <see cref="ICardService"/>, never the repository - that is what keeps workflow
/// validity, card-type rules, sprint scope events, program planning rules, ref-number sequencing and
/// the lifecycle-hook fan-out intact (Specs/PluginDataAccess.md section E).
/// </remarks>
internal sealed class WorkItemData(PluginCallContext _ctx) : IWorkItemData
{
    public async Task<CardDto?> GetAsync(long cardId, CancellationToken ct)
    {
        var projectId = await _ctx.Owners.OfWorkItemAsync(cardId);
        if (projectId is null)
        {
            return null; // doesn't exist - a different answer from "not allowed"
        }
        await _ctx.AuthorizeAsync(PluginCapabilities.WorkItemsRead, projectId.Value, isWrite: false, ct);
        return await _ctx.Cards.GetDtoAsync(cardId);
    }

    public async Task<WorkItemPage> QueryAsync(WorkItemQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var projectIds = await ResolveScopeAsync(query, ct);
        if (projectIds.Count == 0)
        {
            return new WorkItemPage { Total = 0, Items = [] };
        }

        var result = await _ctx.Cards.QueryAsync(new CardQuery
        {
            ProjectIds = projectIds,
            Term = query.Term,
            TypeId = query.TypeId,
            State = query.State,
            AssignedUserId = query.AssignedUserId,
            Tag = query.Tag,
            Sort = query.Sort,
            Descending = query.Descending,
            Offset = Math.Max(0, query.Skip),
            // Capped rather than refused: a plugin asking for everything gets a page and a total
            // telling it there is more, which is the shape that makes callers page properly.
            Limit = Math.Clamp(query.Take, 1, PluginDataLimits.MaxPageSize),
        });

        return new WorkItemPage { Total = result.Total, Items = result.Items };
    }

    /// <summary>
    /// Which projects the search actually runs over. Naming projects narrows and is checked
    /// strictly; naming none searches everything the caller can already see, silently excluding
    /// what it can't - a search is scoped, not refused.
    /// </summary>
    private async Task<IReadOnlyList<long>> ResolveScopeAsync(WorkItemQuery query, CancellationToken ct)
    {
        if (query.ProjectIds is { Count: > 0 })
        {
            foreach (var projectId in query.ProjectIds.Distinct())
            {
                await _ctx.AuthorizeAsync(PluginCapabilities.WorkItemsRead, projectId, isWrite: false, ct);
            }
            return [.. query.ProjectIds.Distinct()];
        }

        var candidates = await _ctx.SearchableProjectsAsync(ct);
        var permitted = new List<long>(candidates.Count);
        foreach (var projectId in candidates)
        {
            if (await _ctx.MayAsync(PluginCapabilities.WorkItemsRead, projectId, ct))
            {
                permitted.Add(projectId);
            }
        }
        return permitted;
    }

    public async Task<CardDto> CreateAsync(CreateWorkItem command, CancellationToken ct)
    {
        await _ctx.AuthorizeAsync(PluginCapabilities.WorkItemsWrite, command.ProjectId, isWrite: true, ct);

        return await _ctx.WriteAsync(() => _ctx.Cards.AddAsync(new CreateCardDto
        {
            ProjectId = command.ProjectId,
            Title = command.Title,
            Type = command.TypeId,
            Description = command.Description,
            StoryPoints = command.StoryPoints,
            Priority = command.Priority,
            Tags = command.Tags?.ToList(),
            EpicId = command.EpicId,
            SprintId = command.SprintId,
            StartDate = command.StartDate,
            DueDate = command.DueDate,
        }, _ctx.AuthorName));
    }

    public async Task<CardDto?> UpdateAsync(long cardId, UpdateWorkItem command, CancellationToken ct)
    {
        var projectId = await _ctx.Owners.OfWorkItemAsync(cardId);
        if (projectId is null)
        {
            return null;
        }
        await _ctx.AuthorizeAsync(PluginCapabilities.WorkItemsWrite, projectId.Value, isWrite: true, ct);

        var current = await _ctx.Cards.GetDtoAsync(cardId);
        if (current is null)
        {
            return null;
        }
        if (command.IsEmpty)
        {
            return current; // nothing was set; don't spend a write or an audit row saying so
        }

        return await _ctx.WriteAsync(() => _ctx.Cards.UpdateAsync(cardId, Merge(current, command)));
    }

    public async Task<IReadOnlyList<CardDto>> UpdateManyAsync(
        IReadOnlyList<long> cardIds, UpdateWorkItem command, CancellationToken ct)
    {
        if (cardIds.Count > PluginDataLimits.MaxBatchSize)
        {
            throw new PluginQuotaExceededException(
                _ctx.Identity.Name, "batch size", PluginDataLimits.MaxBatchSize);
        }

        // Authorize the whole batch before touching anything: a batch that fails halfway leaves the
        // caller with no way to know what landed.
        var targets = new List<long>();
        foreach (var cardId in cardIds.Distinct())
        {
            var projectId = await _ctx.Owners.OfWorkItemAsync(cardId);
            if (projectId is null)
            {
                continue; // not found is not a refusal
            }
            await _ctx.AuthorizeAsync(PluginCapabilities.WorkItemsWrite, projectId.Value, isWrite: true, ct);
            targets.Add(cardId);
        }

        var updated = new List<CardDto>(targets.Count);
        foreach (var cardId in targets)
        {
            var current = await _ctx.Cards.GetDtoAsync(cardId);
            if (current is null)
            {
                continue;
            }
            if (command.IsEmpty)
            {
                updated.Add(current);
                continue;
            }
            var result = await _ctx.WriteAsync(() => _ctx.Cards.UpdateAsync(cardId, Merge(current, command)));
            if (result is not null)
            {
                updated.Add(result);
            }
        }
        return updated;
    }

    public async Task<bool> SetStoryPointsAsync(long cardId, int points, CancellationToken ct)
        => await UpdateAsync(cardId, new UpdateWorkItem { StoryPoints = Math.Max(0, points) }, ct) is not null;

    public async Task<bool> TransitionAsync(long cardId, string state, CancellationToken ct)
    {
        var projectId = await _ctx.Owners.OfWorkItemAsync(cardId);
        if (projectId is null)
        {
            return false;
        }
        await _ctx.AuthorizeAsync(PluginCapabilities.WorkItemsTransition, projectId.Value, isWrite: true, ct);

        // SetStateAsync validates the state against the project's workflow and returns null when it
        // isn't reachable - an invalid state is a bad request, not a denial.
        return await _ctx.WriteAsync(() => _ctx.Cards.SetStateAsync(cardId, state)) is not null;
    }

    public async Task<bool> AssignAsync(long cardId, Guid? userId, CancellationToken ct)
    {
        var projectId = await _ctx.Owners.OfWorkItemAsync(cardId);
        if (projectId is null)
        {
            return false;
        }
        await _ctx.AuthorizeAsync(PluginCapabilities.WorkItemsAssign, projectId.Value, isWrite: true, ct);
        return await _ctx.WriteAsync(() => _ctx.Cards.AssignToUserAsync(cardId, userId)) is not null;
    }

    public async Task<bool> DeleteAsync(long cardId, CancellationToken ct)
    {
        var projectId = await _ctx.Owners.OfWorkItemAsync(cardId);
        if (projectId is null)
        {
            return false;
        }
        await _ctx.AuthorizeAsync(PluginCapabilities.WorkItemsDelete, projectId.Value, isWrite: true, ct);
        return await _ctx.WriteAsync(() => _ctx.Cards.DeleteAsync(cardId));
    }

    /// <summary>
    /// Folds the patch onto the card's current values. <see cref="ICardService.UpdateAsync"/> takes a
    /// whole DTO and replaces what it's given, so anything the plugin didn't set has to be carried
    /// across explicitly - this method is the only thing standing between "set the estimate" and
    /// "blank the description".
    /// </summary>
    private static UpdateCardDto Merge(CardDto current, UpdateWorkItem command) => new()
    {
        // Patched fields.
        Title = command.Title.Or(current.Title),
        Description = command.Description.Or(current.Description),
        StoryPoints = command.StoryPoints.Or(current.StoryPoints),
        Priority = command.Priority.Or(current.Priority),
        Color = command.Color.Or(current.Color),
        Tags = command.Tags.IsSet
            ? command.Tags.Or(null)?.ToList() ?? []
            : current.Tags,
        StartDate = command.StartDate.Or(current.StartDate),
        DueDate = command.DueDate.Or(current.DueDate),
        EpicId = command.EpicId.Or(current.EpicId),

        // Carried across untouched. State and AssignedUserId are here rather than in the patch by
        // design: they need their own capabilities, so this path must never move them.
        BoardId = current.BoardId,
        ColumnId = current.ColumnId,
        SwimlaneId = current.SwimlaneId,
        SprintId = current.SprintId,
        ProgramEpicId = current.ProgramEpicId,
        Type = current.Type,
        State = current.State,
        SortOrder = current.SortOrder,
        AllocatedMinutes = current.AllocatedMinutes,
        SpentMinutes = current.SpentMinutes,
        AssignedUserId = current.AssignedUserId,
        // CreatedByName is not here because it is no longer on the DTO: the server never changes a
        // card's creator, so there is nothing to carry across to protect it.
    };
}
