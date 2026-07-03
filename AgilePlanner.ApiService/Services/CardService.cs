using AgilePlanner.ApiService.Repositories;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

public class CardService(
    CardRepository _cardRepository,
    CommentRepository _commentRepository,
    ColumnRepository _columnRepository,
    UserRepository _userRepository,
    MembershipRepository _membershipRepository,
    ProjectRepository _projectRepository,
    CardLinkRepository _cardLinkRepository,
    IMapper _mapper,
    ILogger<CardService> _logger)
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

    /// <summary>A column is "done" when it is the last (highest-position) column on its board.
    /// Returns whether the target column is done, plus the board it belongs to.</summary>
    private async Task<(bool IsDone, long? BoardId)> ResolveColumnAsync(long? columnId)
    {
        if (columnId is null)
        {
            return (false, null);
        }
        var column = await _columnRepository.GetByIdAsync(columnId.Value);
        if (column is null)
        {
            return (false, null);
        }
        var columns = await _columnRepository.GetByBoardAsync(column.BoardId);
        var maxPosition = columns.Count == 0 ? column.Position : columns.Max(c => c.Position);
        return (column.Position == maxPosition, column.BoardId);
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

    public async Task<CardDto?> GetDtoAsync(long id)
    {
        var card = await _cardRepository.GetByIdAsync(id);
        return card is null ? null : (await EnrichAsync([card]))[0];
    }

    public async Task<IReadOnlyList<CardDto>> GetAllAsync()
        => await EnrichAsync(await _cardRepository.GetAllAsync());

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

        var (isDone, boardId) = await ResolveColumnAsync(newCard.ColumnId);
        if (boardId is not null) newCard.BoardId = boardId;
        newCard.CompletedAt = isDone ? DateTime.UtcNow : null;

        // Place the new card at the end of its column.
        newCard.SortOrder = await _cardRepository.GetMaxSortOrderAsync(newCard.ColumnId) + 1;

        newCard = await _cardRepository.AddAsync(newCard);
        _logger.LogInformation("Created card {CardId} in project {ProjectId}", newCard.Id, newCard.ProjectId);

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

        var (isDone, _) = await ResolveColumnAsync(card.ColumnId);
        card.CompletedAt = isDone ? (card.CompletedAt ?? DateTime.UtcNow) : null;
        card.UpdatedAt = DateTime.UtcNow;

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

        var index = Math.Clamp(move.TargetIndex, 0, target.Count);
        var (isDone, boardId) = await ResolveColumnAsync(move.ColumnId);
        card.ColumnId = move.ColumnId;
        card.SwimlaneId = move.SwimlaneId;
        if (boardId is not null) card.BoardId = boardId;
        card.CompletedAt = isDone ? (card.CompletedAt ?? DateTime.UtcNow) : null;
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

        var all = (await _projectRepository.GetAllAsync()).ToDictionary(p => p.Id);
        if (ProjectHierarchy.ResolveArchiveDeletedCards(card.ProjectId, all))
        {
            return await _cardRepository.DeleteAsync(id);
        }

        await _cardLinkRepository.DeleteForCardAsync(id);
        await _commentRepository.HardDeleteForCardAsync(id);
        await _cardRepository.HardDeleteAsync(card);
        _logger.LogInformation("Permanently deleted card {CardId} (project opts out of archiving)", id);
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
        foreach (var uid in assigneeIds)
        {
            var user = await _userRepository.GetByIdAsync(uid);
            if (user is not null)
            {
                names[uid] = DisplayName(user.FirstName, user.LastName, user.Username);
                images[uid] = user.ProfileImageUrl;
            }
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
