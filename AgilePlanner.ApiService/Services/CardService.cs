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
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

public class CardService(
    ICardRepository _cardRepository,
    ICommentRepository _commentRepository,
    IChecklistRepository _checklistRepository,
    IColumnRepository _columnRepository,
    IUserRepository _userRepository,
    IMembershipRepository _membershipRepository,
    IProjectRepository _projectRepository,
    ISprintRepository _sprintRepository,
    ProjectGraphCache _projectGraph,
    ICardLinkRepository _cardLinkRepository,
    ICardTypeCatalog _cardTypes,
    CardParents _parents,
    AuditReader _audit,
    CardChanges _changes,
    PlannerTransaction _transaction,
    IEnumerable<ICardFieldContributor> _fieldContributors,
    PluginGate _pluginGate,
    IMapper _mapper,
    ILogger<CardService> _logger) : ICardService
{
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
    /// The rules a card's type sets wherever it is (see Specs/CardHierarchy.md): where it may be
    /// created, and that a marker has one date. Throws <see cref="ApiErrorException"/>, which the
    /// API answers with a coded 400.
    /// </summary>
    private async Task ApplyTypeRulesAsync(Card card)
    {
        var all = await _projectGraph.GetAsync();
        var info = await _cardTypes.ResolveAsync(card.CardTypeId);
        if (all.TryGetValue(card.ProjectId, out var project))
        {
            var inProgram = project.Type == ProjectType.Program;
            if (inProgram && info.Scope == CardTypeScope.Project)
            {
                throw new ApiErrorException(CardErrors.TypeNotInPrograms(info.Name));
            }
            if (!inProgram && info.Scope == CardTypeScope.Program)
            {
                throw new ApiErrorException(CardErrors.TypeOnlyInPrograms(info.Name));
            }
        }

        // A marker is a single date: mirror whichever bound was provided onto both.
        if (info.TimelineMarker)
        {
            var date = card.StartDate ?? card.DueDate;
            card.StartDate = date;
            card.DueDate = date;
        }
    }

    /// <summary>
    /// Puts the card under the parent asked for, or under none, by the one rule
    /// (<see cref="CardParents"/>). An illegal pair is refused with its reason.
    /// </summary>
    /// <param name="card">The card, with its project and type already set.</param>
    /// <param name="requested">The parent asked for, or null for none.</param>
    /// <param name="refuseGone">
    /// Whether a parent that is not there is refused. A whole-card save drops it instead, as a
    /// missing column is dropped (<see cref="DropMissingPlacementAsync"/>): the person did not
    /// choose for it to go while their editor was open. A request that only sets the parent is
    /// refused, since its whole point was that parent.
    /// </param>
    /// <param name="enforceDates">
    /// Whether the card's dates must fall inside a parent that holds its children to its dates.
    /// Assigning a parent alone fills dates in but moves none, forward-only: the next reschedule
    /// has to land inside.
    /// </param>
    private async Task ApplyParentAsync(Card card, long? requested, bool refuseGone, bool enforceDates)
    {
        // A parent the card already has is kept as it is, forward-only: a container whose allowed
        // children changed since keeps what it holds, and the card can still be saved.
        var check = requested is long kept && kept == card.ParentId && card.Id != 0
            ? await _cardRepository.GetByIdAsync(kept) is { } current
                ? new ParentCheck(current, null, false)
                : ParentCheck.NotThere
            : await _parents.CheckAsync(card, requested);
        if (check.Gone)
        {
            if (refuseGone)
            {
                throw new ApiErrorException(CardErrors.ParentNotFound());
            }
            _logger.LogWarning("Dropped parent {ParentId} of card {CardId}: it is no longer there", requested, card.Id);
        }
        if (check.Refusal is { } refusal)
        {
            throw new ApiErrorException(refusal);
        }
        card.ParentId = check.Parent?.Id;

        if (check.Parent is not { } parent || !(await _cardTypes.ResolveAsync(parent.CardTypeId)).ChildrenWithinDates)
        {
            return;
        }
        card.StartDate ??= parent.StartDate;
        card.DueDate ??= parent.DueDate;
        if (enforceDates && ProgramPlanning.OutsideRange(parent.StartDate, parent.DueDate, card.StartDate, card.DueDate))
        {
            throw new ApiErrorException(CardErrors.OutsideParentDates(parent.Title, parent.StartDate, parent.DueDate));
        }
    }

    /// <summary>
    /// Blocks date changes on a container that holds its children to its dates, when they would
    /// strand a child outside the new range.
    /// </summary>
    private async Task ValidateNoStrandedChildrenAsync(Card card)
    {
        if (card.Id == 0 || !(await _cardTypes.ResolveAsync(card.CardTypeId)).ChildrenWithinDates)
        {
            return;
        }
        var children = await _cardRepository.GetByParentAsync(card.Id);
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
    /// The card's project id and the kind of its type only - same scalar-lookup rule as above.
    /// </summary>
    public async Task<(long ProjectId, CardTypeKind Kind)?> GetProjectAndKindAsync(long cardId)
    {
        var card = await _cardRepository.GetByIdAsync(cardId);
        return card is null ? null : (card.ProjectId, (await _cardTypes.ResolveAsync(card.CardTypeId)).Kind);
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

        // Its container may have gone while it was away, or no longer be one it may sit under (a
        // subtask's task, now that work holds no cards). Reviving either would leave a card under
        // something that cannot hold it, so the parent is checked as any new one is.
        var parentCheck = await _parents.CheckAsync(card, card.ParentId);
        card.ParentId = parentCheck.Parent?.Id;

        // Everything else is left exactly as it was - CompletedAt included. A restored card that was
        // closed is still closed; restore undoes the deletion, not the work.
        //
        // It arrives as a new card would, so it is compared against nothing: its container may
        // now close or reopen, and no sprint is told it left, since deleting it already said so.
        await _transaction.RunAsync(() => _changes.SaveAsync(card, CardFacts.Absent));

        _logger.LogInformation("Restored card {CardId} to the backlog of project {ProjectId}", id, card.ProjectId);
        return (await EnrichAsync([card]))[0];
    }

    public async Task<EpicsResultDto> GetEpicsAsync(long projectId)
    {
        var all = await _cardRepository.GetByProjectAsync(projectId);

        // Every container of the project, on any level and of any type, built-in or the project's
        // own: what makes a card one is the level its type sits on.
        var ranked = await RankedAsync(all);
        var kinds = ranked.Select(r => (r.Card, r.Kind)).ToList();
        var containers = kinds.Where(k => k.Kind == CardTypeKind.Container).Select(k => k.Card).ToList();

        var rollups = ContainerProgress.Of(kinds);
        var epics = await EnrichAsync(containers);
        foreach (var epic in epics)
        {
            var rollup = rollups.TryGetValue(epic.Id, out var r) ? r : ContainerCounts.Empty;
            epic.ItemCount = rollup.ItemCount;
            epic.DoneItemCount = rollup.DoneItemCount;
            epic.TotalPoints = rollup.TotalPoints;
            epic.DonePoints = rollup.DonePoints;
        }

        // Key 0 is the work under no container, from that same count.
        var unassigned = rollups.TryGetValue(0, out var none) ? none : ContainerCounts.Empty;

        // And for each container level, the work in no container on it.
        var levels = (await _cardTypes.GetLevelsAsync()).Where(l => l.Rank > 0).ToList();
        var outside = ContainerProgress.OutsideLevels(ranked, levels.Select(l => l.Rank).ToList());

        return new EpicsResultDto
        {
            Epics = epics,
            UnassignedItemCount = unassigned.ItemCount,
            UnassignedDoneItemCount = unassigned.DoneItemCount,
            UnassignedTotalPoints = unassigned.TotalPoints,
            UnassignedDonePoints = unassigned.DonePoints,
            OutsideLevels = levels.Select(l => new OutsideLevelDto
            {
                LevelId = l.Id,
                ItemCount = outside[l.Rank].ItemCount,
                DoneItemCount = outside[l.Rank].DoneItemCount,
                TotalPoints = outside[l.Rank].TotalPoints,
                DonePoints = outside[l.Rank].DonePoints,
            }).ToList(),
        };
    }

    public async Task<IReadOnlyList<CardDto>> GetOutsideLevelAsync(long projectId, long levelId)
    {
        var level = (await _cardTypes.GetLevelsAsync()).FirstOrDefault(l => l.Id == levelId);
        if (level is null)
        {
            return [];
        }
        var ranked = await RankedAsync(await _cardRepository.GetByProjectAsync(projectId));
        var byId = ranked.ToDictionary(r => r.Card.Id, r => (r.Card, r.Rank));
        var outside = ranked
            .Where(r => r.Kind == CardTypeKind.WorkItem && !ContainerProgress.RanksAbove(r.Card, byId).Contains(level.Rank))
            .Select(r => r.Card)
            .ToList();
        return await EnrichAsync(outside);
    }

    /// <summary>
    /// Each card with what its type does and the rank of its level; -1 for a marker, which sits on
    /// none.
    /// </summary>
    private async Task<List<(Card Card, CardTypeKind Kind, int Rank)>> RankedAsync(IReadOnlyList<Card> cards)
    {
        var ranked = new List<(Card Card, CardTypeKind Kind, int Rank)>();
        foreach (var card in cards)
        {
            var type = await _cardTypes.ResolveAsync(card.CardTypeId);
            ranked.Add((card, type.Kind, type.Level ?? -1));
        }
        return ranked;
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

    /// <summary>
    /// The shape of every write to a card that exists: load it, change it, and hand it to
    /// <see cref="CardChanges"/>, which saves it and applies whatever follows from the change.
    /// </summary>
    /// <remarks>
    /// A write method says only what it changes. Completion, sprint scope, the containers that
    /// close or reopen and telling plugins are not its to remember, so none of them can be
    /// left out of a new one. The whole of it is one transaction: the card and everything
    /// that followed from it are saved, or nothing is.
    /// </remarks>
    /// <param name="id">The card.</param>
    /// <param name="change">
    /// Changes the card. False when what the request names is not there, in which case the
    /// card must not have been changed yet and nothing is saved.
    /// </param>
    /// <returns>The card as saved, or null when it, or what the request names, is not there.</returns>
    private Task<CardDto?> ChangeAsync(long id, Func<Card, Task<bool>> change) => _transaction.RunAsync(async () =>
    {
        var card = await _cardRepository.GetByIdAsync(id);
        if (card is null)
        {
            return null;
        }

        var before = CardFacts.Of(card);
        if (!await change(card))
        {
            return null;
        }
        await _changes.SaveAsync(card, before);
        return (await EnrichAsync([card]))[0];
    });

    private Task<CardDto?> ChangeAsync(long id, Action<Card> change) => ChangeAsync(id, card =>
    {
        change(card);
        return Task.FromResult(true);
    });

    public async Task<CardDto> AddAsync(CreateCardDto cardDto, string createdBy)
    {
        var newCard = _mapper.Map<Card>(cardDto);

        newCard.CreatedAt = DateTime.UtcNow;
        newCard.UpdatedAt = DateTime.UtcNow;
        newCard.CreatedByName = createdBy;
        await DropMissingPlacementAsync(newCard);
        newCard.AssignedUserId = await ValidateAssigneeAsync(newCard.ProjectId, newCard.AssignedUserId);
        newCard.Tags = CardTags.Normalize(newCard.Tags);
        newCard.StartDate = Timestamps.ToUtc(newCard.StartDate);
        newCard.DueDate = Timestamps.ToUtc(newCard.DueDate);
        // Containers/markers are never in a sprint (see UpdateAsync).
        if (!await _cardTypes.IsSchedulableAsync(newCard.CardTypeId))
        {
            newCard.SprintId = null;
        }
        await ApplyTypeRulesAsync(newCard);
        await ApplyParentAsync(newCard, cardDto.ParentId ?? cardDto.EpicId ?? cardDto.ProgramEpicId,
            refuseGone: false, enforceDates: true);

        // A card added straight to a column starts in that column's state; otherwise "New".
        var (mappedState, boardId) = await ResolveColumnAsync(newCard.ColumnId);
        if (boardId is not null)
        {
            newCard.BoardId = boardId;
        }

        newCard.State = mappedState ?? WorkflowState.NewName;

        // A new card goes last in its project's order, which is also last in its column.
        newCard.SortOrder = CardRank.After((await _cardRepository.GetLastInOrderAsync(newCard.ProjectId))?.SortOrder);

        await _transaction.RunAsync(() => _changes.AddAsync(newCard));
        _logger.LogInformation("Created card {CardId} in project {ProjectId}", newCard.Id, newCard.ProjectId);
        return (await EnrichAsync([newCard]))[0];
    }

    public Task<CardDto?> UpdateAsync(long id, UpdateCardDto dto) => ChangeAsync(id, async card =>
    {
        // This replaces every field with what the editor holds. If the card has been written
        // since the editor loaded it, that would quietly undo the other write: a colleague's
        // drag to another column, saved back to where it was. An editor that says which copy
        // it holds is refused instead, before anything is changed.
        if (dto.Version is uint loaded && !await _cardRepository.ClaimVersionAsync(card, loaded))
        {
            throw new ApiErrorException(CardErrors.ChangedSinceLoaded(), StatusCodes.Status409Conflict);
        }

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
        await ApplyTypeRulesAsync(card);
        await ApplyParentAsync(card, dto.ParentId ?? dto.EpicId ?? dto.ProgramEpicId, refuseGone: false, enforceDates: true);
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

        // Plugin-contributed editor fields. A hook that is told of this change may add to the same
        // plugin state, and the one save stores both.
        ApplyPluginFields(card, dto.PluginFields);
        return true;
    });

    /// <summary>
    /// Drag-and-drop move: place the card into the target column+swimlane cell at the target
    /// index. Only the moved card is written; see <see cref="CardRank"/>.
    /// </summary>
    public Task<CardDto?> MoveAsync(long id, MoveCardDto move) => ChangeAsync(id, async card =>
    {
        // A move names where the card goes. A column or lane that is not there (most often
        // removed a moment ago by somebody else) is nowhere to go, so the move is not found.
        var destination = new CardPlacement(null, move.ColumnId, move.SwimlaneId, null);
        if (await _cardRepository.ExistingPlacementAsync(destination) != destination)
        {
            return false;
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
        return true;
    });

    /// <summary>
    /// List drag (backlog/epic pages): place the card directly before or after another in the
    /// project's order. Every list is a part of that order, so each keeps its own. Only the
    /// moved card is written; see <see cref="CardRank"/>.
    /// </summary>
    public Task<CardDto?> ReorderAsync(long id, ReorderCardDto dto) => ChangeAsync(id, async card =>
    {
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
        return true;
    });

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
    public Task<CardDto?> SetFlagsAsync(long id, FlagCardDto dto) => ChangeAsync(id, card =>
    {
        if (dto.IsFlagged is bool flagged)
        {
            card.IsFlagged = flagged;
        }
        if (dto.IsBlocked is bool blocked)
        {
            card.IsBlocked = blocked;
            card.BlockedReason = blocked && !string.IsNullOrWhiteSpace(dto.BlockedReason)
                ? dto.BlockedReason.Trim()
                : null;
        }
    });

    /// <summary>
    /// Timeline drag: change ONLY the card's planned start/due dates (null clears them).
    /// Every other field is preserved.
    /// </summary>
    public Task<CardDto?> ScheduleAsync(long id, ScheduleCardDto dto) => ChangeAsync(id, async card =>
    {
        card.StartDate = Timestamps.ToUtc(dto.StartDate);
        card.DueDate = Timestamps.ToUtc(dto.DueDate);
        // Timeline drags obey the date rules: a marker stays single-date, a card stays inside a
        // parent that holds its children to its dates, and such a parent can't shrink below its
        // children.
        await ApplyTypeRulesAsync(card);
        await ApplyParentAsync(card, card.ParentId, refuseGone: false, enforceDates: true);
        await ValidateNoStrandedChildrenAsync(card);
        return true;
    });

    /// <summary>
    /// Assignee-lane drag: change ONLY the card's assignee (validated against project
    /// membership; invalid assignees are dropped to null). Every other field is preserved.
    /// </summary>
    public Task<CardDto?> AssignToUserAsync(long id, Guid? userId) => ChangeAsync(id, async card =>
    {
        card.AssignedUserId = await ValidateAssigneeAsync(card.ProjectId, userId);
        return true;
    });

    /// <summary>
    /// Planning-board move: change ONLY the card's sprint. Story points, assignee, and every
    /// other field are preserved. Moving to the backlog also clears the board position (and
    /// completion) so the card re-enters a future sprint cleanly.
    /// </summary>
    public Task<CardDto?> AssignToSprintAsync(long id, long? sprintId) => ChangeAsync(id, async card =>
    {
        // Only schedulable types belong in a sprint. Containers (epics) plan their children;
        // markers (milestones) live on the timeline. Their children go in sprints, not them.
        if (sprintId is not null && !await _cardTypes.IsSchedulableAsync(card.CardTypeId))
        {
            throw new ApiErrorException(CardErrors.NotSprintable((await _cardTypes.ResolveAsync(card.CardTypeId)).Name));
        }

        // A sprint that is not there, or is archived, is not one a card can be put in.
        if (sprintId is long wanted && await _sprintRepository.GetByIdAsync(wanted) is null)
        {
            return false;
        }

        card.SprintId = sprintId;
        if (sprintId is null)
        {
            card.ColumnId = null;
            card.SwimlaneId = null;
            // A closed card returning to the backlog restarts its workflow, which also reopens
            // a container that had closed because this was its last open child.
            if (card.State == WorkflowState.ClosedName)
            {
                card.State = WorkflowState.NewName;
            }
        }
        return true;
    });

    /// <summary>
    /// Sets ONLY a card's workflow state - no full-replace,
    /// so nothing else is touched.
    /// </summary>
    public Task<CardDto?> SetStateAsync(long id, string state) => ChangeAsync(id, card =>
    {
        card.State = string.IsNullOrWhiteSpace(state) ? card.State : state.Trim();
    });

    /// <summary>
    /// Sets ONLY a card's parent, or clears it. Refuses an illegal pairing, or a parent that is no
    /// longer there, so the caller gets a clear reason. Dates are filled in from a parent that
    /// holds its children to its dates, but none are moved (forward-only).
    /// </summary>
    public Task<CardDto?> AssignToParentAsync(long id, long? parentId) => ChangeAsync(id, async card =>
    {
        await ApplyParentAsync(card, parentId, refuseGone: true, enforceDates: false);
        return true;
    });

    /// <summary>
    /// Deletes per the project's setting (inherited through the parent chain): archive
    /// (soft-delete, the default) or permanent removal including comments and links.
    /// </summary>
    public Task<bool> DeleteAsync(long id) => _transaction.RunAsync(() => RemoveAsync(id));

    private async Task<bool> RemoveAsync(long id)
    {
        var card = await _cardRepository.GetByIdAsync(id);
        if (card is null)
        {
            return false;
        }

        // What belongs to the card goes with it: its checklist, through the database when the card
        // is removed outright, and kept for a restore when it is archived. Cards under it are
        // not its belongings, so they stay.
        var before = CardFacts.Of(card);
        var all = await _projectGraph.GetAsync();
        if (ProjectHierarchy.ResolveArchiveDeletedCards(card.ProjectId, all))
        {
            if (!await _cardRepository.DeleteAsync(id))
            {
                return false;
            }
        }
        else
        {
            await _cardLinkRepository.DeleteForCardAsync(id);
            await _commentRepository.HardDeleteForCardAsync(id);
            await _cardRepository.HardDeleteAsync(card);
            _logger.LogInformation("Permanently deleted card {CardId} (project opts out of archiving)", id);
        }

        // Either way the card has gone: an active sprint lost scope, its container's remaining
        // children may now all be closed, and plugins are told.
        await _changes.RemovedAsync(card, before);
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

        var cardIds = dtos.Select(d => d.Id).ToList();
        var counts = await _commentRepository.CountByCardsAsync(cardIds);
        var checklists = await _checklistRepository.CountByCardsAsync(cardIds);

        // Project keys (for "AGP-42"-style refs) and parent titles.
        var projectIds = cards.Select(c => c.ProjectId).Distinct().ToList();
        var keyByProject = (await _projectRepository.GetByIdsAsync(projectIds)).ToDictionary(p => p.Id, p => p.Key);
        var parentIds = cards.Where(c => c.ParentId.HasValue).Select(c => c.ParentId!.Value).Distinct().ToList();
        var parentsById = (await _cardRepository.GetByIdsAsync(parentIds)).ToDictionary(e => e.Id);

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
            var checklist = checklists.GetValueOrDefault(dto.Id);
            dto.ChecklistDone = checklist.Done;
            dto.ChecklistTotal = checklist.Total;
            dto.ProjectKey = keyByProject.GetValueOrDefault(dto.ProjectId, "");
            // Resolved type: display (name/color) plus the capabilities the client gates behavior
            // on, so a custom type renders and behaves correctly without the client knowing its id.
            var info = await _cardTypes.ResolveAsync(dto.Type);
            dto.TypeName = info.Name;
            dto.TypeNameKey = info.NameKey;
            dto.TypeColor = info.Color;
            dto.Schedulable = info.Schedulable;
            dto.TimelineMarker = info.TimelineMarker;
            dto.CanContainChildren = info.CanContainChildren;
            dto.LevelRank = info.Level;
            dto.LevelName = info.LevelName;
            dto.Plannable = info.Plannable;
            // The parent, and the two older names for it, which say nothing about its type: EpicId is
            // a parent in the same project, ProgramEpicId one in the parent program. A parent that
            // is archived is no parent, as it is everywhere else.
            if (dto.ParentId.HasValue && parentsById.TryGetValue(dto.ParentId.Value, out var parent))
            {
                dto.ParentTitle = parent.Title;
                if (parent.ProjectId == dto.ProjectId)
                {
                    dto.EpicId = parent.Id;
                    dto.EpicTitle = parent.Title;
                    // The parent's own color, else its type's, so the tag never needs a default of its own.
                    dto.EpicColor = parent.Color ?? (await _cardTypes.ResolveAsync(parent.CardTypeId)).Color;
                }
                else
                {
                    dto.ProgramEpicId = parent.Id;
                    dto.ProgramEpicTitle = parent.Title;
                }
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
