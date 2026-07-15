using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AgilePlanner.PluginSdk;
using AutoMapper;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

public class CardService(
    ICardRepository _cardRepository,
    ICommentRepository _commentRepository,
    IColumnRepository _columnRepository,
    IUserRepository _userRepository,
    IMembershipRepository _membershipRepository,
    IProjectRepository _projectRepository,
    ProjectGraphCache _projectGraph,
    ICardLinkRepository _cardLinkRepository,
    IEnumerable<ICardLifecycleHook> _lifecycleHooks,
    IEnumerable<ICardFieldContributor> _fieldContributors,
    PluginGate _pluginGate,
    IMapper _mapper,
    ILogger<CardService> _logger) : ICardService
{
    /// <summary>A card's epic must be an Epic-type card in the same project; otherwise dropped.
    /// Epics themselves can't be nested inside other epics.</summary>
    private async Task<long?> ValidateEpicAsync(long projectId, CardType cardType, long? epicId)
    {
        if (epicId is null || cardType == CardType.Epic)
        {
            return null;
        }
        var epic = await _cardRepository.GetByIdAsync(epicId.Value);
        if (epic is null || epic.ProjectId != projectId || epic.Type != CardType.Epic)
        {
            _logger.LogWarning("Ignored epic {EpicId}: not an epic in project {ProjectId}", epicId, projectId);
            return null;
        }
        return epicId;
    }

    /// <summary>Resolves the workflow state a column maps to (defaulting to the column's name),
    /// plus the board it belongs to. Completion is driven purely by the "Closed" state — never
    /// by column position — so restructuring a board can't corrupt completion.</summary>
    private async Task<(string? MappedState, long? BoardId)> ResolveColumnAsync(long? columnId)
    {
        if (columnId is null)
        {
            return (null, null);
        }
        var column = await _columnRepository.GetByIdAsync(columnId.Value);
        if (column is null)
        {
            return (null, null);
        }
        var mapped = string.IsNullOrWhiteSpace(column.MappedState) ? column.Name : column.MappedState;
        return (mapped, column.BoardId);
    }

    /// <summary>Postgres timestamptz requires UTC kinds; date-only values arrive Unspecified.</summary>
    private static DateTime? ToUtc(DateTime? value) =>
        value is null || value.Value.Kind == DateTimeKind.Utc
            ? value
            : DateTime.SpecifyKind(value.Value, DateTimeKind.Utc);

    /// <summary>Keeps CompletedAt in lockstep with the state: stamped when the card enters
    /// "Closed" (preserved while it stays there), cleared when it leaves.</summary>
    private static void ApplyCompletion(Card card)
    {
        card.CompletedAt = card.State == WorkflowState.ClosedName
            ? card.CompletedAt ?? DateTime.UtcNow
            : null;
    }

    private static CardSnapshot Snapshot(Card card) => new()
    {
        Id = card.Id,
        ProjectId = card.ProjectId,
        Number = card.Number,
        Title = card.Title,
        Type = (int)card.Type,
        State = card.State,
        AssignedUserId = card.AssignedUserId,
        CompletedAt = card.CompletedAt,
    };

    /// <summary>Merges values into the card's PluginState under the given plugin key. Null
    /// values remove the entry; other plugins' sections are untouched.</summary>
    private static void MergePluginState(Card card, string pluginKey, IReadOnlyDictionary<string, object?> values)
    {
        var root = card.PluginState is null
            ? new JsonObject()
            : JsonNode.Parse(card.PluginState.RootElement.GetRawText()) as JsonObject ?? new JsonObject();

        JsonObject section;
        if (root[pluginKey] is JsonObject existing)
        {
            root.Remove(pluginKey); // detach so it can be re-added below
            section = existing;
        }
        else
        {
            section = new JsonObject();
        }

        foreach (var pair in values)
        {
            if (pair.Value is null)
            {
                section.Remove(pair.Key);
            }
            else
            {
                section[pair.Key] = JsonSerializer.SerializeToNode(pair.Value);
            }
        }

        root[pluginKey] = section;
        card.PluginState = JsonDocument.Parse(root.ToJsonString());
    }

    /// <summary>
    /// Fans a lifecycle event out to plugin hooks (filtered per project through the plugin
    /// gate) AFTER the core operation succeeded. A failing hook is logged and skipped —
    /// plugins never break card operations. Returns true when a hook wrote data into the
    /// card's plugin state (the caller persists it; ignored for deletes).
    /// </summary>
    private async Task<bool> RunLifecycleHooksAsync(CardLifecycleEvent lifecycleEvent, Card card)
    {
        var wroteData = false;
        foreach (var hook in _lifecycleHooks)
        {
            if (!_pluginGate.IsEnabledForProject(hook, card.ProjectId))
            {
                continue;
            }
            try
            {
                var data = await hook.OnCardEventAsync(lifecycleEvent, Snapshot(card), CancellationToken.None);
                if (data is { Count: > 0 } && lifecycleEvent != CardLifecycleEvent.Deleted)
                {
                    MergePluginState(card, hook.Key, data);
                    wroteData = true;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Card lifecycle hook {Hook} failed for card {CardId} ({Event})",
                    hook.Key, card.Id, lifecycleEvent);
            }
        }
        return wroteData;
    }

    /// <summary>Applies plugin-contributed field values from the editor into the card's
    /// plugin state. Only fields advertised by a contributor that is enabled for the card's
    /// project are accepted; empty values clear the stored field.</summary>
    private void ApplyPluginFields(Card card, Dictionary<string, Dictionary<string, string?>>? fields)
    {
        if (fields is null || fields.Count == 0)
        {
            return;
        }
        foreach (var pair in fields)
        {
            var contributor = _fieldContributors.FirstOrDefault(c =>
                string.Equals(c.Key, pair.Key, StringComparison.OrdinalIgnoreCase) &&
                _pluginGate.IsEnabledForProject(c, card.ProjectId));
            if (contributor is null)
            {
                _logger.LogWarning("Ignored plugin fields for '{Key}': no enabled contributor", pair.Key);
                continue;
            }
            var known = contributor.Fields.Select(f => f.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var accepted = pair.Value
                .Where(kv => known.Contains(kv.Key))
                .ToDictionary(kv => kv.Key, kv => (object?)(string.IsNullOrWhiteSpace(kv.Value) ? null : kv.Value.Trim()));
            if (accepted.Count > 0)
            {
                MergePluginState(card, contributor.Key, accepted);
            }
        }
    }

    /// <summary>A card may only be assigned to a member of its project; otherwise the assignment is dropped.</summary>
    private async Task<Guid?> ValidateAssigneeAsync(long projectId, Guid? assignedUserId)
    {
        if (assignedUserId is null)
        {
            return null;
        }
        if (await _membershipRepository.GetAsync(projectId, assignedUserId.Value) is null)
        {
            _logger.LogWarning("Ignored assignee {UserId}: not a member of project {ProjectId}", assignedUserId, projectId);
            return null;
        }
        return assignedUserId;
    }

    /// <summary>The card's project id only — for permission gates, which don't need the
    /// enriched DTO (that costs several queries per call).</summary>
    public Task<long?> GetProjectIdAsync(long cardId) => _cardRepository.GetProjectIdAsync(cardId);

    public async Task<CardDto?> GetDtoAsync(long id)
    {
        var card = await _cardRepository.GetByIdAsync(id);
        return card is null ? null : (await EnrichAsync([card]))[0];
    }

    public async Task<IReadOnlyList<CardDto>> GetByBoardAsync(long boardId)
        => await EnrichAsync(await _cardRepository.GetByBoardAsync(boardId));

    public async Task<IReadOnlyList<CardDto>> GetBySprintAsync(long sprintId)
        => await EnrichAsync(await _cardRepository.GetBySprintAsync(sprintId));

    public async Task<IReadOnlyList<CardDto>> GetBacklogAsync(long projectId)
        => await EnrichAsync(await _cardRepository.GetBacklogByProjectAsync(projectId));

    public async Task<IReadOnlyList<CardDto>> GetAssignedToAsync(Guid userId, IReadOnlyCollection<long> projectIds)
        => await EnrichAsync(await _cardRepository.GetByAssigneeAsync(userId, projectIds));

    public async Task<IReadOnlyList<CardDto>> GetByProjectAsync(long projectId)
        => await EnrichAsync(await _cardRepository.GetByProjectAsync(projectId));

    public async Task<IReadOnlyList<CardDto>> SearchAsync(long projectId, string term, CardType? type, int limit)
        => await EnrichAsync(await _cardRepository.SearchAsync(projectId, term, type, Math.Clamp(limit, 1, 50)));

    public async Task<IReadOnlyList<CardDto>> SearchAcrossAsync(
        IReadOnlyCollection<long> projectIds, string term, CardType? type, int limit)
        => await EnrichAsync(await _cardRepository.SearchAcrossAsync(projectIds, term, type, Math.Clamp(limit, 1, 50)));

    public async Task<CardDto> AddAsync(CreateCardDto cardDto, string createdBy)
    {
        var newCard = _mapper.Map<Card>(cardDto);

        newCard.CreatedAt = DateTime.UtcNow;
        newCard.UpdatedAt = DateTime.UtcNow;
        newCard.CreatedByName = createdBy;
        newCard.AssignedUserId = await ValidateAssigneeAsync(newCard.ProjectId, newCard.AssignedUserId);
        newCard.EpicId = await ValidateEpicAsync(newCard.ProjectId, newCard.Type, newCard.EpicId);

        // Jira-style per-project sequence, never reused (max includes soft-deleted cards).
        newCard.Number = await _cardRepository.GetMaxNumberAsync(newCard.ProjectId) + 1;

        // A card added straight to a column starts in that column's state; otherwise "New".
        var (mappedState, boardId) = await ResolveColumnAsync(newCard.ColumnId);
        if (boardId is not null)
        {
            newCard.BoardId = boardId;
        }

        newCard.State = mappedState ?? WorkflowState.NewName;
        ApplyCompletion(newCard);

        // Place the new card at the end of its column.
        newCard.SortOrder = await _cardRepository.GetMaxSortOrderAsync(newCard.ColumnId) + 1;

        newCard = await _cardRepository.AddAsync(newCard);
        _logger.LogInformation("Created card {CardId} in project {ProjectId}", newCard.Id, newCard.ProjectId);

        // Plugin hooks run after the card exists (they get its id/number); any data they
        // return lands in the card's plugin state.
        if (await RunLifecycleHooksAsync(CardLifecycleEvent.Created, newCard))
        {
            newCard = await _cardRepository.UpdateAsync(newCard);
        }

        return (await EnrichAsync([newCard]))[0];
    }

    public async Task<CardDto?> UpdateAsync(long id, UpdateCardDto dto)
    {
        var card = await _cardRepository.GetByIdAsync(id);
        if (card is null)
        {
            return null;
        }

        card.Title = dto.Title;
        card.Description = dto.Description;
        card.Type = (CardType)dto.Type;
        card.BoardId = dto.BoardId;
        card.ColumnId = dto.ColumnId;
        card.SwimlaneId = dto.SwimlaneId;
        card.SprintId = dto.SprintId;
        card.Priority = dto.Priority;
        card.StoryPoints = dto.StoryPoints;
        card.AllocatedMinutes = dto.AllocatedMinutes;
        card.SpentMinutes = dto.SpentMinutes;
        card.StartDate = ToUtc(dto.StartDate);
        card.DueDate = ToUtc(dto.DueDate);
        card.Color = dto.Color;
        card.EpicId = await ValidateEpicAsync(card.ProjectId, (CardType)dto.Type, dto.EpicId);
        card.AssignedUserId = await ValidateAssigneeAsync(card.ProjectId, dto.AssignedUserId);
        if (!string.IsNullOrWhiteSpace(dto.CreatedByName))
        {
            card.CreatedByName = dto.CreatedByName.Trim();
        }
        if (dto.SortOrder.HasValue)
        {
            card.SortOrder = dto.SortOrder;
        }
        if (!string.IsNullOrWhiteSpace(dto.State))
        {
            card.State = dto.State.Trim();
        }

        ApplyCompletion(card);
        card.UpdatedAt = DateTime.UtcNow;

        // Plugin-contributed editor fields, then update hooks — both write into the card's
        // plugin state and are persisted by the single save below.
        ApplyPluginFields(card, dto.PluginFields);
        await RunLifecycleHooksAsync(CardLifecycleEvent.Updated, card);

        card = await _cardRepository.UpdateAsync(card);
        return (await EnrichAsync([card]))[0];
    }

    /// <summary>
    /// Drag-and-drop move: place the card into the target column+swimlane cell at the target
    /// index and renumber the affected cells so SortOrder stays dense and stable.
    /// </summary>
    public async Task<CardDto?> MoveAsync(long id, MoveCardDto move)
    {
        var card = await _cardRepository.GetByIdAsync(id);
        if (card is null)
        {
            return null;
        }

        var sourceColumnId = card.ColumnId;
        var sourceSwimlaneId = card.SwimlaneId;
        var cellChanged = sourceColumnId != move.ColumnId || sourceSwimlaneId != move.SwimlaneId;

        // Pull the destination cell without the moved card, then splice it back in at the target index.
        var target = (await _cardRepository.GetByCellOrderedAsync(move.ColumnId, move.SwimlaneId))
            .Where(c => c.Id != id)
            .ToList();

        // An explicit index positions the card (same-cell reorder); null preserves its rank —
        // the card slots into the target cell wherever its current SortOrder places it.
        var index = move.TargetIndex is int requested
            ? Math.Clamp(requested, 0, target.Count)
            : target.Count(c => (c.SortOrder ?? 0) < (card.SortOrder ?? 0)
                || ((c.SortOrder ?? 0) == (card.SortOrder ?? 0) && c.Id < card.Id));
        var (mappedState, boardId) = await ResolveColumnAsync(move.ColumnId);
        card.ColumnId = move.ColumnId;
        card.SwimlaneId = move.SwimlaneId;
        if (boardId is not null)
        {
            card.BoardId = boardId;
        }
        // Dropping a card into a column moves it to that column's state.
        if (mappedState is not null)
        {
            card.State = mappedState;
        }
        ApplyCompletion(card);
        card.UpdatedAt = DateTime.UtcNow;
        target.Insert(index, card);

        for (var i = 0; i < target.Count; i++)
        {
            target[i].SortOrder = i;
            target[i].UpdatedAt = DateTime.UtcNow;
        }

        // If the card changed cells, renumber the source cell too.
        if (cellChanged)
        {
            var source = (await _cardRepository.GetByCellOrderedAsync(sourceColumnId, sourceSwimlaneId))
                .Where(c => c.Id != id)
                .ToList();
            for (var i = 0; i < source.Count; i++)
            {
                source[i].SortOrder = i;
            }
        }

        await _cardRepository.SaveChangesAsync();
        return (await EnrichAsync([card]))[0];
    }

    /// <summary>
    /// List drag (backlog/epic pages): place the card before/after a neighbor in the
    /// project-wide ordering, then renumber the whole project densely. Renumbering keeps
    /// every filtered view (backlog, epic children, board cells) in a consistent relative
    /// order because subsequences preserve their order.
    /// </summary>
    public async Task<CardDto?> ReorderAsync(long id, ReorderCardDto dto)
    {
        var card = await _cardRepository.GetByIdAsync(id);
        if (card is null)
        {
            return null;
        }

        // Ties happen (board moves renumber per cell), so break them by Id for determinism —
        // the same ordering the read queries use.
        var ordered = (await _cardRepository.GetByProjectAsync(card.ProjectId))
            .Where(c => c.Id != id)
            .OrderBy(c => c.SortOrder ?? long.MaxValue)
            .ThenBy(c => c.Id)
            .ToList();

        var index = ordered.Count;
        if (dto.BeforeCardId is long before)
        {
            var i = ordered.FindIndex(c => c.Id == before);
            index = i >= 0 ? i : ordered.Count;
        }
        else if (dto.AfterCardId is long after)
        {
            var i = ordered.FindIndex(c => c.Id == after);
            index = i >= 0 ? i + 1 : ordered.Count;
        }

        ordered.Insert(index, card);
        for (var i = 0; i < ordered.Count; i++)
        {
            if (ordered[i].SortOrder != i)
            {
                ordered[i].SortOrder = i;
            }
        }
        card.UpdatedAt = DateTime.UtcNow;

        await _cardRepository.SaveChangesAsync();
        return (await EnrichAsync([card]))[0];
    }

    /// <summary>
    /// Context-menu markers: change ONLY the flag/blocked status. Null fields are left
    /// untouched; unblocking clears the blocked reason.
    /// </summary>
    public async Task<CardDto?> SetFlagsAsync(long id, FlagCardDto dto)
    {
        var card = await _cardRepository.GetByIdAsync(id);
        if (card is null)
        {
            return null;
        }

        if (dto.IsFlagged is bool flagged)
        {
            card.IsFlagged = flagged;
        }
        if (dto.IsBlocked is bool blocked)
        {
            card.IsBlocked = blocked;
            card.BlockedReason = blocked ? NormalizeReason(dto.BlockedReason) : null;
        }
        card.UpdatedAt = DateTime.UtcNow;

        card = await _cardRepository.UpdateAsync(card);
        return (await EnrichAsync([card]))[0];

        static string? NormalizeReason(string? reason)
            => string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
    }

    /// <summary>
    /// Timeline drag: change ONLY the card's planned start/due dates (null clears them).
    /// Every other field is preserved.
    /// </summary>
    public async Task<CardDto?> ScheduleAsync(long id, ScheduleCardDto dto)
    {
        var card = await _cardRepository.GetByIdAsync(id);
        if (card is null)
        {
            return null;
        }

        card.StartDate = ToUtc(dto.StartDate);
        card.DueDate = ToUtc(dto.DueDate);
        card.UpdatedAt = DateTime.UtcNow;

        card = await _cardRepository.UpdateAsync(card);
        return (await EnrichAsync([card]))[0];
    }

    /// <summary>
    /// Assignee-lane drag: change ONLY the card's assignee (validated against project
    /// membership; invalid assignees are dropped to null). Every other field is preserved.
    /// </summary>
    public async Task<CardDto?> AssignToUserAsync(long id, Guid? userId)
    {
        var card = await _cardRepository.GetByIdAsync(id);
        if (card is null)
        {
            return null;
        }

        card.AssignedUserId = await ValidateAssigneeAsync(card.ProjectId, userId);
        card.UpdatedAt = DateTime.UtcNow;

        card = await _cardRepository.UpdateAsync(card);
        return (await EnrichAsync([card]))[0];
    }

    /// <summary>
    /// Planning-board move: change ONLY the card's sprint. Story points, assignee, and every
    /// other field are preserved. Moving to the backlog also clears the board position (and
    /// completion) so the card re-enters a future sprint cleanly.
    /// </summary>
    public async Task<CardDto?> AssignToSprintAsync(long id, long? sprintId)
    {
        var card = await _cardRepository.GetByIdAsync(id);
        if (card is null)
        {
            return null;
        }

        card.SprintId = sprintId;
        if (sprintId is null)
        {
            card.ColumnId = null;
            card.SwimlaneId = null;
            // A closed card returning to the backlog restarts its workflow.
            if (card.State == WorkflowState.ClosedName)
            {
                card.State = WorkflowState.NewName;
            }
            card.CompletedAt = null;
        }
        card.UpdatedAt = DateTime.UtcNow;

        card = await _cardRepository.UpdateAsync(card);
        return (await EnrichAsync([card]))[0];
    }

    /// <summary>
    /// Epic-board move: change ONLY the card's epic membership; every other field is preserved.
    /// </summary>
    public async Task<CardDto?> AssignToEpicAsync(long id, long? epicId)
    {
        var card = await _cardRepository.GetByIdAsync(id);
        if (card is null)
        {
            return null;
        }

        card.EpicId = await ValidateEpicAsync(card.ProjectId, card.Type, epicId);
        card.UpdatedAt = DateTime.UtcNow;

        card = await _cardRepository.UpdateAsync(card);
        return (await EnrichAsync([card]))[0];
    }

    /// <summary>
    /// Deletes per the project's setting (inherited through the parent chain): archive
    /// (soft-delete, the default) or permanent removal including comments and links.
    /// </summary>
    public async Task<bool> DeleteAsync(long id)
    {
        var card = await _cardRepository.GetByIdAsync(id);
        if (card is null)
        {
            return false;
        }

        var all = await _projectGraph.GetAsync();
        if (ProjectHierarchy.ResolveArchiveDeletedCards(card.ProjectId, all))
        {
            var archived = await _cardRepository.DeleteAsync(id);
            if (archived)
            {
                await RunLifecycleHooksAsync(CardLifecycleEvent.Deleted, card);
            }
            return archived;
        }

        await _cardLinkRepository.DeleteForCardAsync(id);
        await _commentRepository.HardDeleteForCardAsync(id);
        await _cardRepository.HardDeleteAsync(card);
        _logger.LogInformation("Permanently deleted card {CardId} (project opts out of archiving)", id);
        await RunLifecycleHooksAsync(CardLifecycleEvent.Deleted, card);
        return true;
    }

    /// <summary>Maps cards to DTOs and fills in assignee display name + comment counts.</summary>
    private async Task<List<CardDto>> EnrichAsync(IReadOnlyList<Card> cards)
    {
        var dtos = cards.Select(_mapper.Map<CardDto>).ToList();
        if (dtos.Count == 0)
        {
            return dtos;
        }

        var counts = await _commentRepository.CountByCardsAsync(dtos.Select(d => d.Id).ToList());

        // Project keys (for "AGP-42"-style refs) and epic titles.
        var projectIds = cards.Select(c => c.ProjectId).Distinct().ToList();
        var keyByProject = (await _projectRepository.GetByIdsAsync(projectIds)).ToDictionary(p => p.Id, p => p.Key);
        var epicIds = cards.Where(c => c.EpicId.HasValue).Select(c => c.EpicId!.Value).Distinct().ToList();
        var epicsById = (await _cardRepository.GetByIdsAsync(epicIds)).ToDictionary(e => e.Id);

        var assigneeIds = cards.Where(c => c.AssignedUserId.HasValue)
                               .Select(c => c.AssignedUserId!.Value)
                               .Distinct()
                               .ToList();
        var names = new Dictionary<Guid, string>();
        var images = new Dictionary<Guid, string?>();
        foreach (var user in await _userRepository.GetByIdsAsync(assigneeIds))
        {
            names[user.Id] = DisplayName(user.FirstName, user.LastName, user.Username);
            images[user.Id] = user.ProfileImageUrl;
        }

        foreach (var dto in dtos)
        {
            dto.CommentCount = counts.TryGetValue(dto.Id, out var n) ? n : 0;
            dto.ProjectKey = keyByProject.GetValueOrDefault(dto.ProjectId, "");
            if (dto.EpicId.HasValue && epicsById.TryGetValue(dto.EpicId.Value, out var epic))
            {
                dto.EpicTitle = epic.Title;
                dto.EpicColor = epic.Color;
            }
            if (dto.AssignedUserId.HasValue && names.TryGetValue(dto.AssignedUserId.Value, out var name))
            {
                dto.AssignedUserName = name;
                dto.AssignedUserImageUrl = images.GetValueOrDefault(dto.AssignedUserId.Value);
            }
        }

        return dtos;
    }

    private static string DisplayName(string? first, string? last, string username)
    {
        var full = $"{first} {last}".Trim();
        return string.IsNullOrWhiteSpace(full) ? username : full;
    }
}
