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
    AuditReader _audit,
    CardChanges _changes,
    PlannerTransaction _transaction,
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
        // Timeline drags obey the program date rules: milestones stay single-date, parented
        // epics stay inside their Program Epic, and a Program Epic can't shrink below its
        // children.
        await ValidateProgramRulesAsync(card);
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
    /// Epic-board move: change ONLY the card's epic membership; every other field is preserved.
    /// </summary>
    public Task<CardDto?> AssignToEpicAsync(long id, long? epicId) => ChangeAsync(id, async card =>
    {
        // Either epic may close or reopen: the set of children changed on both sides.
        card.EpicId = await ValidateEpicAsync(card.ProjectId, card.BuiltInType, epicId);
        return true;
    });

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
    /// so nothing else is touched.
    /// </summary>
    public Task<CardDto?> SetStateAsync(long id, string state) => ChangeAsync(id, card =>
    {
        card.State = string.IsNullOrWhiteSpace(state) ? card.State : state.Trim();
    });

    /// <summary>
    /// Sets ONLY a card's subtask parent (or clears it). Throws (-> 400) on an illegal pairing so
    /// the caller gets a clear reason, rather than silently dropping like the create path.
    /// </summary>
    public Task<CardDto?> AssignToParentAsync(long id, long? parentId) => ChangeAsync(id, async card =>
    {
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
        return true;
    });

    /// <summary>
    /// Program-timeline assignment: change ONLY the card's Program Epic parent (bulk-assign
    /// workflow). The target must be a Program Epic of the card's project's parent program.
    /// Undated epics inherit the parent's window; existing dates are left alone even when
    /// outside it (forward-only - the next reschedule must land inside the range, and the
    /// outlier is obvious on the timeline).
    /// </summary>
    public Task<CardDto?> AssignToProgramEpicAsync(long id, long? programEpicId) => ChangeAsync(id, async card =>
    {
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

        // Subtasks can't outlive their parent (they'd be invisible orphans - non-schedulable
        // with a dangling ParentId), so remove them first, honoring the project's archive setting.
        foreach (var child in await _cardRepository.GetByParentAsync(id))
        {
            await RemoveAsync(child.Id);
        }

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
            var checklist = checklists.GetValueOrDefault(dto.Id);
            dto.ChecklistDone = checklist.Done;
            dto.ChecklistTotal = checklist.Total;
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
