using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// A card's checklist. See Specs/CardHierarchy.md, "Checklists".
/// </summary>
/// <remarks>
/// Positions are kept dense (0, 1, 2, ...) by every write, so the order a reader sees is the order
/// the list was left in, with no gaps to explain.
/// </remarks>
public class ChecklistService(
    IChecklistRepository _items,
    IMapper _mapper,
    ILogger<ChecklistService> _logger) : IChecklistService
{
    public async Task<IReadOnlyList<ChecklistItemDto>> GetAsync(long cardId)
        => (await _items.GetByCardAsync(cardId)).Select(_mapper.Map<ChecklistItemDto>).ToList();

    public async Task<ChecklistItemDto> AddAsync(long cardId, CreateChecklistItemDto dto)
    {
        var item = _mapper.Map<CardChecklistItem>(dto);
        item.Title = ValidTitle(dto.Title);
        item.CardId = cardId;
        item.Position = (await _items.GetByCardAsync(cardId)).Count;

        item = await _items.AddAsync(item);
        _logger.LogInformation("Added checklist item {ItemId} to card {CardId}", item.Id, cardId);
        return _mapper.Map<ChecklistItemDto>(item);
    }

    public async Task<ChecklistItemDto?> UpdateAsync(long cardId, long itemId, UpdateChecklistItemDto dto)
    {
        var item = await _items.GetByIdAsync(itemId);
        if (item is null || item.CardId != cardId)
        {
            return null;
        }

        if (dto.Title is not null)
        {
            item.Title = ValidTitle(dto.Title);
        }
        if (dto.IsDone is bool done && done != item.IsDone)
        {
            item.IsDone = done;
            item.CompletedAt = done ? DateTime.UtcNow : null;
        }

        await _items.SaveAsync([item]);
        return _mapper.Map<ChecklistItemDto>(item);
    }

    public async Task<bool> DeleteAsync(long cardId, long itemId)
    {
        var item = await _items.GetByIdAsync(itemId);
        if (item is null || item.CardId != cardId || !await _items.DeleteAsync(itemId))
        {
            return false;
        }

        var rest = await _items.GetByCardAsync(cardId);
        if (Renumber(rest))
        {
            await _items.SaveAsync(rest);
        }
        return true;
    }

    public async Task<IReadOnlyList<ChecklistItemDto>> ReorderAsync(long cardId, IReadOnlyList<long> itemIds)
    {
        var items = await _items.GetByCardAsync(cardId);
        var byId = items.ToDictionary(i => i.Id);
        if (itemIds.Count != items.Count || itemIds.Distinct().Count() != items.Count || !itemIds.All(byId.ContainsKey))
        {
            throw new ApiErrorException(ChecklistErrors.OrderMismatch());
        }

        var ordered = itemIds.Select(id => byId[id]).ToList();
        if (Renumber(ordered))
        {
            await _items.SaveAsync(ordered);
        }
        return ordered.Select(_mapper.Map<ChecklistItemDto>).ToList();
    }

    /// <summary>
    /// Gives each item its index as its position. True when any of them moved.
    /// </summary>
    private static bool Renumber(IReadOnlyList<CardChecklistItem> items)
    {
        var moved = false;
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].Position != i)
            {
                items[i].Position = i;
                moved = true;
            }
        }
        return moved;
    }

    private static string ValidTitle(string? title)
    {
        var trimmed = title?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            throw new ApiErrorException(ChecklistErrors.TitleRequired());
        }
        if (trimmed.Length > CardChecklistItem.TitleMaxLength)
        {
            throw new ApiErrorException(ChecklistErrors.TitleTooLong(CardChecklistItem.TitleMaxLength));
        }
        return trimmed;
    }
}
