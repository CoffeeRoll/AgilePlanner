using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Repositories.Search;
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
    ISprintRepository _sprintRepository,
    ISprintScopeEventRepository _scopeEvents,
    ProjectGraphCache _projectGraph,
    ICardLinkRepository _cardLinkRepository,
    ICardTypeCatalog _cardTypes,
    AuditReader _audit,
    IEnumerable<ICardLifecycleHook> _lifecycleHooks,
    IEnumerable<ICardFieldContributor> _fieldContributors,
    PluginGate _pluginGate,
    IMapper _mapper,
    ILogger<CardService> _logger) : ICardService
{
    /// <summary>
    /// A card's epic must be an Epic-type card in the same project; otherwise dropped.
    /// Epics themselves can't be nested inside other epics, and ProgramEpics never belong to
    /// project epics. Milestones MAY link to an epic (a marker for that epic's work).
    /// </summary>
    private async Task<long?> ValidateEpicAsync(long projectId, CardType? cardType, long? epicId)
    {
        if (epicId is null || cardType is CardType.Epic or CardType.ProgramEpic)
        {
            return null;
        }
        var epic = await _cardRepository.GetByIdAsync(epicId.Value);
        if (epic is null || epic.ProjectId != projectId || epic.BuiltInType != CardType.Epic)
        {
            _logger.LogWarning("Ignored epic {EpicId}: not an epic in project {ProjectId}", epicId, projectId);
            return null;
        }
        return epicId;
    }

    /// <summary>
    /// Drops whichever of a card's board, column, lane and sprint is not there, as an epic that
    /// does not fit is dropped.
    /// </summary>
    /// <remarks>
    /// For a save that carries the card's placement along with everything else: creating a
    /// card, and the editor's save, which sends back the column and lane it loaded. A column
    /// removed while the editor was open would otherwise fail the whole save, since the
    /// database refuses a card that names a missing row, for something the person did not
    /// choose. A request that is itself a placement (a move, an assignment to a sprint) is
    /// refused instead; see those methods.
    /// </remarks>
    private async Task DropMissingPlacementAsync(Card card)
    {
        var named = new CardPlacement(card.BoardId, card.ColumnId, card.SwimlaneId, card.SprintId);
        var found = await _cardRepository.ExistingPlacementAsync(named);
        if (found == named)
        {
            return;
        }
        _logger.LogWarning(
            "Card {CardId} named a board, column, lane or sprint that does not exist: {Named} kept as {Found}",
            card.Id, named, found);
        (card.BoardId, card.ColumnId, card.SwimlaneId, card.SprintId) = found;
    }

    /// <summary>
    /// Program planning rules (see Specs/Programs.md), enforced FORWARD-ONLY: they apply to
    /// the card being created/edited, never retroactively to untouched cards. Mutates the
    /// card (date defaulting, milestone date mirroring, clearing inapplicable ProgramEpicId)
    /// and throws <see cref="ApiErrorException"/> on violations, which the API answers with a
    /// coded 400.
    /// Parenting to a Program Epic is OPTIONAL - the schedule constraints (date defaulting
    /// and containment) apply only when a parent is set.
    /// </summary>
    private async Task ValidateProgramRulesAsync(Card card)
    {
        var all = await _projectGraph.GetAsync();
        if (!all.TryGetValue(card.ProjectId, out var project))
        {
            return;
        }
        var isProgram = project.Type == ProjectType.Program;
        var parent = project.ParentProjectId is long pid && all.TryGetValue(pid, out var p) ? p : null;
        var parentIsProgram = parent?.Type == ProjectType.Program;

        // Type gating: programs plan ONLY program-level types; ProgramEpics exist only in
        // programs. Milestones are timeline markers available everywhere. (A custom type has a
        // null BuiltInType, so it is neither - rejected in a program, unconstrained elsewhere.)
        if (isProgram && card.BuiltInType is not (CardType.ProgramEpic or CardType.Milestone))
        {
            throw new ApiErrorException(CardErrors.ProgramTypesOnly());
        }
        if (!isProgram && card.BuiltInType == CardType.ProgramEpic)
        {
            throw new ApiErrorException(CardErrors.ProgramEpicOutsideProgram());
        }

        // Milestones are a single date: mirror whichever bound was provided onto both.
        if (card.BuiltInType == CardType.Milestone)
        {
            var date = card.StartDate ?? card.DueDate;
            card.StartDate = date;
            card.DueDate = date;
            card.ProgramEpicId = null;
            return;
        }

        // Who MAY parent to a ProgramEpic in the PARENT program: Epics of a parented project,
        // and ProgramEpics of a parented program. Parenting is optional; everything else
        // never carries one.
        var mayHaveProgramParent = parentIsProgram &&
            ((card.BuiltInType == CardType.Epic && !isProgram) || (card.BuiltInType == CardType.ProgramEpic && isProgram));

        if (!mayHaveProgramParent)
        {
            card.ProgramEpicId = null;
            return;
        }
        if (card.ProgramEpicId is not long programEpicId)
        {
            return;
        }

        var programEpic = await _cardRepository.GetByIdAsync(programEpicId);
        if (programEpic is null || programEpic.BuiltInType != CardType.ProgramEpic || programEpic.ProjectId != parent!.Id)
        {
            throw new ApiErrorException(CardErrors.ParentProgramEpicElsewhere(parent!.Name));
        }

        // Dates: default from the parent Program Epic, then containment within its range.
        card.StartDate ??= programEpic.StartDate;
        card.DueDate ??= programEpic.DueDate;
        if (ProgramPlanning.OutsideRange(programEpic.StartDate, programEpic.DueDate, card.StartDate, card.DueDate))
        {
            throw new ApiErrorException(CardErrors.OutsideProgramEpicDates(programEpic.StartDate, programEpic.DueDate));
        }
    }

    /// <summary>
    /// Blocks date changes on a ProgramEpic that would strand child items (epics of child
    /// projects / Program Epics of child programs) outside its new range.
    /// </summary>
    private async Task ValidateNoStrandedChildrenAsync(Card card)
    {
        if (card.BuiltInType != CardType.ProgramEpic || card.Id == 0)
        {
            return;
        }
        var children = await _cardRepository.GetByProgramEpicAsync(card.Id);
        var stranded = children
            .Where(c => ProgramPlanning.OutsideRange(card.StartDate, card.DueDate, c.StartDate, c.DueDate))
            .ToList();
        if (stranded.Count > 0)
        {
            var all = await _projectGraph.GetAsync();
            var refs = string.Join(", ", stranded.Take(5).Select(c =>
                $"{(all.TryGetValue(c.ProjectId, out var p) ? p.Key : "?")}-{c.Number}"));
            throw new ApiErrorException(CardErrors.WouldStrandChildren(
                stranded.Count, refs + (stranded.Count > 5 ? ", ..." : "")));
        }
    }

    /// <summary>
    /// Records scope changes for ACTIVE sprints - a card entering or leaving one mid-flight
    /// is exactly what "scope change" means on the sprint report. Inactive sprints record
    /// nothing (planning a future sprint isn't a scope change), and sprint COMPLETION
    /// carryover bypasses this path entirely (it edits cards via the repository). Title and
    /// points are snapshotted so the log survives later edits and deletes.
    /// </summary>
    private async Task RecordSprintScopeAsync(Card card, long? fromSprintId, long? toSprintId)
    {
        if (fromSprintId == toSprintId)
        {
            return;
        }
        if (fromSprintId is long from)
        {
            await AddEventAsync(from, added: false);
        }
        if (toSprintId is long to)
        {
            await AddEventAsync(to, added: true);
        }

        async Task AddEventAsync(long sprintId, bool added)
        {
            var sprint = await _sprintRepository.GetByIdAsync(sprintId);
            if (sprint is null || !sprint.IsActive)
            {
                return;
            }
            await _scopeEvents.AddAsync(new SprintScopeEvent
            {
                SprintId = sprintId,
                CardId = card.Id,
                CardTitle = card.Title,
                StoryPoints = card.StoryPoints,
                Added = added,
                OccurredAt = DateTime.UtcNow,
            });
        }
    }

    /// <summary>
    /// Resolves the workflow state a column maps to (defaulting to the column's name),
    /// plus the board it belongs to. Completion is driven purely by the "Closed" state - never
    /// by column position - so restructuring a board can't corrupt completion.
    /// </summary>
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

    /// <summary>
    /// Keeps CompletedAt in lockstep with the state: stamped when the card enters
    /// "Closed" (preserved while it stays there), cleared when it leaves.
    /// </summary>
    private static void ApplyCompletion(Card card)
    {
        card.CompletedAt = card.State == WorkflowState.ClosedName
            ? card.CompletedAt ?? DateTime.UtcNow
            : null;
    }

    /// <summary>
    /// Completion rollup: a container type (epic / program epic) closes when ALL its children are
    /// closed, and reopens when any child reopens. Answers "all the epic's work is done but the
    /// epic did nothing". Recurses up (an epic closing can complete its program epic). Only types
    /// flagged <c>RollUpCompletion</c> auto-close; an empty container never does.
    /// </summary>
    private async Task RollUpParentCompletionAsync(long? parentId)
    {
        if (parentId is null)
        {
            return;
        }
        var parent = await _cardRepository.GetByIdAsync(parentId.Value);
        if (parent is null || !await _cardTypes.RollsUpCompletionAsync(parent.CardTypeId))
        {
            return;
        }

        // Children hang off different FKs: epics own EpicId members, program epics own
        // ProgramEpicId members.
        var children = parent.BuiltInType == CardType.ProgramEpic
            ? await _cardRepository.GetByProgramEpicAsync(parent.Id)
            : await _cardRepository.GetByEpicAsync(parent.Id);
        if (children.Count == 0)
        {
            return;
        }

        var newState = CardRollup.ResolveState(children.Select(c => c.State).ToList(), parent.State);
        if (newState is null)
        {
            return; // already in the right state - nothing to do (and no needless recursion)
        }

        parent.State = newState;
        ApplyCompletion(parent);
        parent.UpdatedAt = DateTime.UtcNow;
        await _cardRepository.UpdateAsync(parent);

        // The parent's own completion just changed, so its parent may need to roll up too.
        await RollUpParentCompletionAsync(parent.EpicId ?? parent.ProgramEpicId);
    }

    private static CardSnapshot Snapshot(Card card) => new()
    {
        Id = card.Id,
        ProjectId = card.ProjectId,
        Number = card.Number,
        Title = card.Title,
        Type = (int)card.CardTypeId,
        State = card.State,
        AssignedUserId = card.AssignedUserId,
        CompletedAt = card.CompletedAt,
    };


    /// <summary>
    /// Fans a lifecycle event out to plugin hooks (filtered per project through the plugin
    /// gate) AFTER the core operation succeeded. A failing hook is logged and skipped -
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
                    card.PluginState = PluginStateWriter.Merge(card.PluginState, hook.Key, data);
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

    /// <summary>
    /// Applies plugin-contributed field values from the editor into the card's
    /// plugin state. Only fields advertised by a contributor that is enabled for the card's
    /// project are accepted; empty values clear the stored field.
    /// </summary>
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
            var accepted = PluginStateWriter.AcceptDeclared(contributor.Fields, pair.Value);
            if (accepted.Count > 0)
            {
                card.PluginState = PluginStateWriter.Merge(card.PluginState, contributor.Key, accepted);
            }
        }
    }

    /// <summary>
    /// A card may only be assigned to a member of its project; otherwise the assignment is dropped.
    /// </summary>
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

    /// <summary>
    /// The card's project id only - for permission gates, which don't need the
    /// enriched DTO (that costs several queries per call).
    /// </summary>
    public Task<long?> GetProjectIdAsync(long cardId) => _cardRepository.GetProjectIdAsync(cardId);

    /// <summary>
    /// The card's project id and built-in type only - same scalar-lookup rule as above.
    /// The type is null for a custom type (never an epic-like program item).
    /// </summary>
    public async Task<(long ProjectId, CardType? BuiltInType)?> GetProjectAndTypeAsync(long cardId)
    {
        var card = await _cardRepository.GetByIdAsync(cardId);
        return card is null ? null : (card.ProjectId, card.BuiltInType);
    }

    public async Task<CardDto?> GetDtoAsync(long id)
    {
        var card = await _cardRepository.GetByIdAsync(id);
        return card is null ? null : (await EnrichAsync([card]))[0];
    }

    /// <summary>
    /// Ref lookup for the human-readable /cards/LAND-1 URLs: project key
    /// (case-insensitive) + per-project number.
    /// </summary>
    public async Task<CardDto?> GetDtoByRefAsync(string projectKey, int number)
    {
        var all = await _projectGraph.GetAsync();
        var project = all.Values.FirstOrDefault(p =>
            p.Key.Equals(projectKey, StringComparison.OrdinalIgnoreCase));
        if (project is null)
        {
            return null;
        }
        var card = await _cardRepository.GetByProjectAndNumberAsync(project.Id, number);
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

    public async Task<IReadOnlyList<CardDto>> GetEpicItemsAsync(long projectId, long? epicId)
        => await EnrichAsync(await _cardRepository.GetEpicItemsAsync(projectId, epicId));

    public async Task<IReadOnlyList<CardDto>> GetArchivedAsync(long projectId, bool deleted)
    {
        var cards = await EnrichAsync(deleted
            ? await _cardRepository.GetDeletedByProjectAsync(projectId)
            : await _cardRepository.GetClosedByProjectAsync(projectId));

        if (!deleted || cards.Count == 0)
        {
            return cards;
        }

        // Who deleted each of these, in one batched lookup over the audit trail, which records
        // exactly this.
        var stamps = await _audit.LatestAsync(
            nameof(Card), AuditAction.Deleted, [.. cards.Select(c => c.Id)]);

        foreach (var card in cards)
        {
            if (stamps.TryGetValue(card.Id, out var stamp))
            {
                card.DeletedByName = stamp.UserName;
                card.DeletedAt = stamp.At;
            }
            // Else: deleted before the trail existed. Left null so the UI says "deleted" plainly
            // rather than attributing it to someone who may not have done it.
        }

        return cards;
    }

    public async Task<long?> GetDeletedProjectIdAsync(long id)
        => (await _cardRepository.GetDeletedByIdAsync(id))?.ProjectId;

    public async Task<CardDto?> RestoreAsync(long id)
    {
        var card = await _cardRepository.GetDeletedByIdAsync(id);
        if (card is null)
        {
            return null;
        }

        card.IsDeleted = false;

        // Back to the BACKLOG, never to where it was. Its sprint may be over, its column may have
        // been renamed or removed, and a card reappearing mid-board is a surprise nobody asked for.
        // The backlog is the one destination that is always valid - the same reason sprint
        // completion carries unfinished work there.
        card.SprintId = null;
        card.ColumnId = null;
        card.SwimlaneId = null;

        // Its container may have been deleted while it was away. Reviving a reference to something
        // that is gone would leave a card whose epic cannot be opened.
        if (card.EpicId is long epicId && await _cardRepository.GetByIdAsync(epicId) is null)
        {
            card.EpicId = null;
        }
        if (card.ParentId is long parentId && await _cardRepository.GetByIdAsync(parentId) is null)
        {
            card.ParentId = null;
        }
        if (card.ProgramEpicId is long programEpicId && await _cardRepository.GetByIdAsync(programEpicId) is null)
        {
            card.ProgramEpicId = null;
        }

        // Everything else is left exactly as it was - CompletedAt included. A restored card that was
        // closed is still closed; restore undoes the deletion, not the work.
        card.UpdatedAt = DateTime.UtcNow;
        card = await _cardRepository.UpdateAsync(card);

        _logger.LogInformation("Restored card {CardId} to the backlog of project {ProjectId}", id, card.ProjectId);

        // A card coming back can complete or reopen its container, exactly as one arriving would.
        await RollUpParentCompletionAsync(card.EpicId ?? card.ProgramEpicId);

        return (await EnrichAsync([card]))[0];
    }

    public async Task<EpicsResultDto> GetEpicsAsync(long projectId)
    {
        var all = await _cardRepository.GetByProjectAsync(projectId);

        // Container KIND, not the CanContainChildren flag. That flag means "may hold children", and
        // the built-in Task sets it because tasks host subtasks - so testing it made every task an
        // epic, and a project with 100 tasks reported 100 epics. Kind is the question being asked:
        // is this a bucket that groups work, or work itself?
        //
        // Still not the built-in Epic enum, which is the original bug: a project's custom container
        // types ("Initiative", "Workstream") group work and roll up completion exactly like epics,
        // and belong here by construction. Markers are a different kind and fall out for free.
        var containers = new List<Card>();
        foreach (var card in all)
        {
            var info = await _cardTypes.ResolveAsync(card.CardTypeId);
            if (info.Kind == CardTypeKind.Container)
            {
                containers.Add(card);
            }
        }

        var rollups = await _cardRepository.GetEpicRollupsAsync(projectId);
        var epics = await EnrichAsync(containers);
        foreach (var epic in epics)
        {
            var rollup = rollups.TryGetValue(epic.Id, out var r) ? r : ContainerCounts.Empty;
            epic.ItemCount = rollup.ItemCount;
            epic.DoneItemCount = rollup.DoneItemCount;
            epic.TotalPoints = rollup.TotalPoints;
            epic.DonePoints = rollup.DonePoints;
        }

        // Key 0 is the no-epic bucket from that same grouping.
        var unassigned = rollups.TryGetValue(0, out var none) ? none : ContainerCounts.Empty;

        return new EpicsResultDto
        {
            Epics = epics,
            UnassignedItemCount = unassigned.ItemCount,
            UnassignedDoneItemCount = unassigned.DoneItemCount,
            UnassignedTotalPoints = unassigned.TotalPoints,
            UnassignedDonePoints = unassigned.DonePoints,
        };
    }

    public async Task<IReadOnlyList<CardDto>> SearchAsync(long projectId, string term, long? typeId, int limit)
        => await EnrichAsync(await _cardRepository.SearchAsync(projectId, term, typeId, Math.Clamp(limit, 1, 50)));

    public Task<QueryCardsResultDto> QueryAsync(CardQuery query) => QueryAsync(_mapper.Map<CardSearch>(query));

    public async Task<QueryCardsResultDto> QueryAsync(CardSearch search)
    {
        var (total, items) = await _cardRepository.QueryAsync(search);
        return new QueryCardsResultDto { Total = total, Items = [.. await EnrichAsync(items)] };
    }

    public async Task<IReadOnlyList<CardDto>> SearchAcrossAsync(
        IReadOnlyCollection<long> projectIds, string term, long? typeId, int limit)
        => await EnrichAsync(await _cardRepository.SearchAcrossAsync(projectIds, term, typeId, Math.Clamp(limit, 1, 50)));

    public async Task<CardDto> AddAsync(CreateCardDto cardDto, string createdBy)
    {
        var newCard = _mapper.Map<Card>(cardDto);

        newCard.CreatedAt = DateTime.UtcNow;
        newCard.UpdatedAt = DateTime.UtcNow;
        newCard.CreatedByName = createdBy;
        await DropMissingPlacementAsync(newCard);
        newCard.AssignedUserId = await ValidateAssigneeAsync(newCard.ProjectId, newCard.AssignedUserId);
        newCard.EpicId = await ValidateEpicAsync(newCard.ProjectId, newCard.BuiltInType, newCard.EpicId);
        newCard.ParentId = await ValidateParentAsync(newCard.ProjectId, newCard.CardTypeId, newCard.Id, newCard.ParentId);
        newCard.Tags = CardTags.Normalize(newCard.Tags);
        newCard.StartDate = Timestamps.ToUtc(newCard.StartDate);
        newCard.DueDate = Timestamps.ToUtc(newCard.DueDate);
        // Containers/markers are never in a sprint (see UpdateAsync).
        if (!await _cardTypes.IsSchedulableAsync(newCard.CardTypeId))
        {
            newCard.SprintId = null;
        }
        await ValidateProgramRulesAsync(newCard);

        // A card added straight to a column starts in that column's state; otherwise "New".
        var (mappedState, boardId) = await ResolveColumnAsync(newCard.ColumnId);
        if (boardId is not null)
        {
            newCard.BoardId = boardId;
        }

        newCard.State = mappedState ?? WorkflowState.NewName;
        ApplyCompletion(newCard);

        // A new card goes last in its project's order, which is also last in its column.
        newCard.SortOrder = CardRank.After((await _cardRepository.GetLastInOrderAsync(newCard.ProjectId))?.SortOrder);

        // Jira-style per-project sequence, never reused: the next number after the highest the
        // project has ever had, soft-deleted cards included.
        await _cardRepository.AddNumberedAsync(newCard.ProjectId, [newCard]);
        _logger.LogInformation("Created card {CardId} in project {ProjectId}", newCard.Id, newCard.ProjectId);

        // A card born straight into an active sprint is added scope.
        await RecordSprintScopeAsync(newCard, fromSprintId: null, toSprintId: newCard.SprintId);

        // Plugin hooks run after the card exists (they get its id/number); any data they
        // return lands in the card's plugin state.
        if (await RunLifecycleHooksAsync(CardLifecycleEvent.Created, newCard))
        {
            newCard = await _cardRepository.UpdateAsync(newCard);
        }

        // Adding an open child reopens a container that had rolled up to closed.
        await RollUpParentCompletionAsync(newCard.EpicId ?? newCard.ProgramEpicId);

        return (await EnrichAsync([newCard]))[0];
    }

    public async Task<CardDto?> UpdateAsync(long id, UpdateCardDto dto)
    {
        var card = await _cardRepository.GetByIdAsync(id);
        if (card is null)
        {
            return null;
        }

        var previousSprintId = card.SprintId;
        card.Title = dto.Title;
        card.Description = dto.Description;
        card.CardTypeId = dto.Type;
        card.BoardId = dto.BoardId;
        card.ColumnId = dto.ColumnId;
        card.SwimlaneId = dto.SwimlaneId;
        // A non-schedulable type (container/marker) never belongs to a sprint. Enforce the
        // invariant here so the full-update path can't slip a sprint onto an epic/milestone.
        card.SprintId = await _cardTypes.IsSchedulableAsync(card.CardTypeId) ? dto.SprintId : null;
        await DropMissingPlacementAsync(card);
        card.Priority = dto.Priority;
        card.StoryPoints = dto.StoryPoints;
        card.AllocatedMinutes = dto.AllocatedMinutes;
        card.SpentMinutes = dto.SpentMinutes;
        card.StartDate = Timestamps.ToUtc(dto.StartDate);
        card.DueDate = Timestamps.ToUtc(dto.DueDate);
        card.Color = dto.Color;
        card.Tags = CardTags.Normalize(dto.Tags);
        card.EpicId = await ValidateEpicAsync(card.ProjectId, card.BuiltInType, dto.EpicId);
        card.ProgramEpicId = dto.ProgramEpicId;
        await ValidateProgramRulesAsync(card);
        await ValidateNoStrandedChildrenAsync(card);
        card.AssignedUserId = await ValidateAssigneeAsync(card.ProjectId, dto.AssignedUserId);
        // CreatedByName is deliberately absent. Who raised an item is a fact about the past, and an
        // editable one is worse than no record at all: it reads like provenance while being
        // reassignable by anyone who can edit the card. The plugin patch path already carried it
        // across untouched (WorkItemData), so this makes the two agree.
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

        // Plugin-contributed editor fields, then update hooks - both write into the card's
        // plugin state and are persisted by the single save below.
        ApplyPluginFields(card, dto.PluginFields);
        await RunLifecycleHooksAsync(CardLifecycleEvent.Updated, card);

        card = await _cardRepository.UpdateAsync(card);
        await RecordSprintScopeAsync(card, previousSprintId, card.SprintId);
        // A state edit can complete/reopen the card's container.
        await RollUpParentCompletionAsync(card.EpicId ?? card.ProgramEpicId);
        return (await EnrichAsync([card]))[0];
    }

    /// <summary>
    /// Drag-and-drop move: place the card into the target column+swimlane cell at the target
    /// index. Only the moved card is written; see <see cref="CardRank"/>.
    /// </summary>
    public async Task<CardDto?> MoveAsync(long id, MoveCardDto move)
    {
        var card = await _cardRepository.GetByIdAsync(id);
        if (card is null)
        {
            return null;
        }

        // A move names where the card goes. A column or lane that is not there (most often
        // removed a moment ago by somebody else) is nowhere to go, so the move is not found.
        var destination = new CardPlacement(null, move.ColumnId, move.SwimlaneId, null);
        if (await _cardRepository.ExistingPlacementAsync(destination) != destination)
        {
            return null;
        }

        // An explicit index says where the card goes among the cards already in the cell. With
        // none, the card keeps its rank and so falls wherever that puts it.
        if (move.TargetIndex is int requested)
        {
            var cell = (await _cardRepository.GetByCellOrderedAsync(move.ColumnId, move.SwimlaneId))
                .Where(c => c.Id != id && c.ProjectId == card.ProjectId)
                .ToList();
            var index = Math.Clamp(requested, 0, cell.Count);
            await PlaceInCellAsync(card, index > 0 ? cell[index - 1] : null, index < cell.Count ? cell[index] : null);
        }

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

        await _cardRepository.SaveChangesAsync();
        // Moving to/from the Closed column can complete/reopen the card's container.
        await RollUpParentCompletionAsync(card.EpicId ?? card.ProgramEpicId);
        return (await EnrichAsync([card]))[0];
    }

    /// <summary>
    /// List drag (backlog/epic pages): place the card directly before or after another in the
    /// project's order. Every list is a part of that order, so each keeps its own. Only the
    /// moved card is written; see <see cref="CardRank"/>.
    /// </summary>
    public async Task<CardDto?> ReorderAsync(long id, ReorderCardDto dto)
    {
        var card = await _cardRepository.GetByIdAsync(id);
        if (card is null)
        {
            return null;
        }

        var anchorId = dto.BeforeCardId ?? dto.AfterCardId;
        var anchor = anchorId is long named && named != id ? await _cardRepository.GetByIdAsync(named) : null;
        if (anchor is not null && anchor.ProjectId != card.ProjectId)
        {
            anchor = null;
        }

        if (anchor is null)
        {
            // Nothing to go beside (or no such card in this project): last.
            await PlaceBetweenAsync(card, await _cardRepository.GetLastInOrderAsync(card.ProjectId, id), null);
        }
        else if (dto.BeforeCardId is not null)
        {
            await PlaceBetweenAsync(card, await _cardRepository.GetNeighbourInOrderAsync(anchor, before: true, id), anchor);
        }
        else
        {
            await PlaceBetweenAsync(card, anchor, await _cardRepository.GetNeighbourInOrderAsync(anchor, before: false, id));
        }
        card.UpdatedAt = DateTime.UtcNow;

        await _cardRepository.SaveChangesAsync();
        return (await EnrichAsync([card]))[0];
    }

    /// <summary>
    /// Places a card between two cards of one board cell.
    /// </summary>
    /// <remarks>
    /// The cell's cards are only some of the project's, and other lists (an epic's children, a
    /// backlog) read the same order. So a card dropped first or last in a cell is put directly
    /// beside the one neighbour it has, not a whole gap away from it, which would carry it past
    /// cards of other lists that nobody dragged it past. Dropped into an empty cell, it has no
    /// neighbour to be placed against and keeps its rank.
    /// </remarks>
    private async Task PlaceInCellAsync(Card card, Card? previous, Card? next)
    {
        if (previous is null && next is null)
        {
            return;
        }
        previous ??= await _cardRepository.GetNeighbourInOrderAsync(next!, before: true, card.Id);
        next ??= await _cardRepository.GetNeighbourInOrderAsync(previous!, before: false, card.Id);
        await PlaceBetweenAsync(card, previous, next);
    }

    /// <summary>
    /// Gives a card the rank that puts it between two others in its project's order (either
    /// may be missing, at an end), writing only that card while there is room between them.
    /// </summary>
    private async Task PlaceBetweenAsync(Card card, Card? previous, Card? next)
    {
        // A neighbour with no rank yet has no number to be placed against.
        var ranked = (previous is null || previous.SortOrder is not null) && (next is null || next.SortOrder is not null);
        if (ranked && CardRank.Between(previous?.SortOrder, next?.SortOrder) is long rank)
        {
            card.SortOrder = rank;
            return;
        }

        // No room left between the two. The whole project gets fresh ranks, in the order it is
        // in now with this card in its new place, and the room is back for a long time.
        var ordered = (await _cardRepository.GetByProjectAsync(card.ProjectId))
            .Where(c => c.Id != card.Id)
            .OrderBy(c => c.SortOrder ?? long.MaxValue)
            .ThenBy(c => c.Id)
            .ToList();
        var index = next is not null
            ? ordered.FindIndex(c => c.Id == next.Id)
            : previous is not null ? ordered.FindIndex(c => c.Id == previous.Id) + 1 : ordered.Count;
        ordered.Insert(index < 0 ? ordered.Count : index, card);
        for (var i = 0; i < ordered.Count; i++)
        {
            ordered[i].SortOrder = CardRank.At(i);
        }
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

        card.StartDate = Timestamps.ToUtc(dto.StartDate);
        card.DueDate = Timestamps.ToUtc(dto.DueDate);
        // Timeline drags obey the program date rules: milestones stay single-date, parented
        // epics stay inside their Program Epic, and a Program Epic can't shrink below its
        // children.
        await ValidateProgramRulesAsync(card);
        await ValidateNoStrandedChildrenAsync(card);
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

        // Only schedulable types belong in a sprint. Containers (epics) plan their children;
        // markers (milestones) live on the timeline. Their children go in sprints, not them.
        if (sprintId is not null && !await _cardTypes.IsSchedulableAsync(card.CardTypeId))
        {
            throw new ApiErrorException(CardErrors.NotSprintable((await _cardTypes.ResolveAsync(card.CardTypeId)).Name));
        }

        // A sprint that is not there, or is archived, is not one a card can be put in.
        if (sprintId is long wanted && await _sprintRepository.GetByIdAsync(wanted) is null)
        {
            return null;
        }

        var previousSprintId = card.SprintId;
        var wasClosed = card.State == WorkflowState.ClosedName;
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
        await RecordSprintScopeAsync(card, previousSprintId, card.SprintId);
        // Reopening a card (Closed -> New on return to backlog) can reopen a rolled-up parent.
        if (wasClosed && card.State != WorkflowState.ClosedName)
        {
            await RollUpParentCompletionAsync(card.EpicId ?? card.ProgramEpicId);
        }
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

        var previousEpicId = card.EpicId;
        card.EpicId = await ValidateEpicAsync(card.ProjectId, card.BuiltInType, epicId);
        card.UpdatedAt = DateTime.UtcNow;

        card = await _cardRepository.UpdateAsync(card);
        // Moving a child between epics can complete/reopen either side (the set of children on
        // each end changed).
        await RollUpParentCompletionAsync(card.EpicId);
        if (previousEpicId != card.EpicId)
        {
            await RollUpParentCompletionAsync(previousEpicId);
        }
        return (await EnrichAsync([card]))[0];
    }

    /// <summary>
    /// Validates a subtask parent for the create path: the parent must be a same-project
    /// schedulable container the child may sit under (see <see cref="CardHierarchy"/>). Invalid
    /// parents are dropped (null), mirroring <see cref="ValidateEpicAsync"/>.
    /// </summary>
    private async Task<long?> ValidateParentAsync(long projectId, long childTypeId, long childId, long? parentId)
    {
        if (parentId is null || parentId == childId)
        {
            return null;
        }
        var parent = await _cardRepository.GetByIdAsync(parentId.Value);
        if (parent is null || parent.ProjectId != projectId ||
            !CardHierarchy.CanParent(await _cardTypes.ResolveAsync(childTypeId), await _cardTypes.ResolveAsync(parent.CardTypeId)))
        {
            _logger.LogWarning("Ignored parent {ParentId}: not a valid subtask parent in project {ProjectId}", parentId, projectId);
            return null;
        }
        return parentId;
    }

    /// <summary>
    /// A card's subtasks (its ParentId children).
    /// </summary>
    public async Task<IReadOnlyList<CardDto>> GetByParentAsync(long parentId)
        => await EnrichAsync(await _cardRepository.GetByParentAsync(parentId));

    /// <summary>
    /// Sets ONLY a card's workflow state (used to check a subtask off) - no full-replace,
    /// so nothing else is touched. Updates completion and rolls up the parent.
    /// </summary>
    public async Task<CardDto?> SetStateAsync(long id, string state)
    {
        var card = await _cardRepository.GetByIdAsync(id);
        if (card is null)
        {
            return null;
        }
        card.State = string.IsNullOrWhiteSpace(state) ? card.State : state.Trim();
        ApplyCompletion(card);
        card.UpdatedAt = DateTime.UtcNow;
        card = await _cardRepository.UpdateAsync(card);
        await RollUpParentCompletionAsync(card.EpicId ?? card.ProgramEpicId);
        return (await EnrichAsync([card]))[0];
    }

    /// <summary>
    /// Sets ONLY a card's subtask parent (or clears it). Throws (-> 400) on an illegal pairing so
    /// the caller gets a clear reason, rather than silently dropping like the create path.
    /// </summary>
    public async Task<CardDto?> AssignToParentAsync(long id, long? parentId)
    {
        var card = await _cardRepository.GetByIdAsync(id);
        if (card is null)
        {
            return null;
        }

        if (parentId is null)
        {
            card.ParentId = null;
        }
        else
        {
            if (parentId == id)
            {
                throw new ApiErrorException(CardErrors.OwnParent());
            }
            var parent = await _cardRepository.GetByIdAsync(parentId.Value);
            if (parent is null || parent.ProjectId != card.ProjectId)
            {
                throw new ApiErrorException(CardErrors.ParentInAnotherProject());
            }
            var childInfo = await _cardTypes.ResolveAsync(card.CardTypeId);
            var parentInfo = await _cardTypes.ResolveAsync(parent.CardTypeId);
            if (!CardHierarchy.CanParent(childInfo, parentInfo))
            {
                throw new ApiErrorException(CardErrors.CannotParent(childInfo.Name, parentInfo.Name));
            }
            card.ParentId = parentId;
        }

        card.UpdatedAt = DateTime.UtcNow;
        card = await _cardRepository.UpdateAsync(card);
        return (await EnrichAsync([card]))[0];
    }

    /// <summary>
    /// Program-timeline assignment: change ONLY the card's Program Epic parent (bulk-assign
    /// workflow). The target must be a Program Epic of the card's project's parent program.
    /// Undated epics inherit the parent's window; existing dates are left alone even when
    /// outside it (forward-only - the next reschedule must land inside the range, and the
    /// outlier is obvious on the timeline).
    /// </summary>
    public async Task<CardDto?> AssignToProgramEpicAsync(long id, long? programEpicId)
    {
        var card = await _cardRepository.GetByIdAsync(id);
        if (card is null)
        {
            return null;
        }
        if (card.BuiltInType is not (CardType.Epic or CardType.ProgramEpic))
        {
            throw new ApiErrorException(CardErrors.OnlyEpicsJoinProgramEpics());
        }

        if (programEpicId is long peId)
        {
            var all = await _projectGraph.GetAsync();
            var parent = all.TryGetValue(card.ProjectId, out var project) &&
                project.ParentProjectId is long pid && all.TryGetValue(pid, out var p) &&
                p.Type == ProjectType.Program ? p : null;
            var programEpic = parent is null ? null : await _cardRepository.GetByIdAsync(peId);
            if (programEpic is null || programEpic.BuiltInType != CardType.ProgramEpic || programEpic.ProjectId != parent!.Id)
            {
                throw new ApiErrorException(CardErrors.ProgramEpicOutsideParentProgram());
            }
            card.StartDate ??= programEpic.StartDate;
            card.DueDate ??= programEpic.DueDate;
        }

        card.ProgramEpicId = programEpicId;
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

        // Subtasks can't outlive their parent (they'd be invisible orphans - non-schedulable
        // with a dangling ParentId), so remove them first, honoring the project's archive setting.
        foreach (var child in await _cardRepository.GetByParentAsync(id))
        {
            await DeleteAsync(child.Id);
        }

        // Deleting a card out of an active sprint is removed scope.
        await RecordSprintScopeAsync(card, card.SprintId, toSprintId: null);

        // Removing a child changes its container's child set - the remaining ones may now all be
        // closed. Recompute after the delete (the deleted card is excluded from the child query).
        var parentId = card.EpicId ?? card.ProgramEpicId;

        var all = await _projectGraph.GetAsync();
        if (ProjectHierarchy.ResolveArchiveDeletedCards(card.ProjectId, all))
        {
            var archived = await _cardRepository.DeleteAsync(id);
            if (archived)
            {
                await RunLifecycleHooksAsync(CardLifecycleEvent.Deleted, card);
                await RollUpParentCompletionAsync(parentId);
            }
            return archived;
        }

        await _cardLinkRepository.DeleteForCardAsync(id);
        await _commentRepository.HardDeleteForCardAsync(id);
        await _cardRepository.HardDeleteAsync(card);
        _logger.LogInformation("Permanently deleted card {CardId} (project opts out of archiving)", id);
        await RunLifecycleHooksAsync(CardLifecycleEvent.Deleted, card);
        await RollUpParentCompletionAsync(parentId);
        return true;
    }

    /// <summary>
    /// Maps cards to DTOs and fills in assignee display name + comment counts.
    /// </summary>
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
        // Related cards to enrich from: epic, program-epic, and subtask parents.
        var epicIds = cards.Where(c => c.EpicId.HasValue).Select(c => c.EpicId!.Value)
            .Concat(cards.Where(c => c.ProgramEpicId.HasValue).Select(c => c.ProgramEpicId!.Value))
            .Concat(cards.Where(c => c.ParentId.HasValue).Select(c => c.ParentId!.Value))
            .Distinct().ToList();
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
            // Resolved type: display (name/color) plus the capabilities the client gates behavior
            // on, so a custom type renders and behaves correctly without the client knowing its id.
            var info = await _cardTypes.ResolveAsync(dto.Type);
            dto.TypeName = info.Name;
            dto.TypeColor = info.Color;
            dto.Schedulable = info.Schedulable;
            dto.TimelineMarker = info.TimelineMarker;
            dto.CanContainChildren = info.CanContainChildren;
            if (dto.ParentId.HasValue && epicsById.TryGetValue(dto.ParentId.Value, out var parent))
            {
                dto.ParentTitle = parent.Title;
            }
            if (dto.EpicId.HasValue && epicsById.TryGetValue(dto.EpicId.Value, out var epic))
            {
                dto.EpicTitle = epic.Title;
                // The epic's own color, else its type's, so the tag never needs a default of its own.
                dto.EpicColor = epic.Color ?? (await _cardTypes.ResolveAsync(epic.CardTypeId)).Color;
            }
            if (dto.ProgramEpicId.HasValue && epicsById.TryGetValue(dto.ProgramEpicId.Value, out var programEpic))
            {
                dto.ProgramEpicTitle = programEpic.Title;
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
