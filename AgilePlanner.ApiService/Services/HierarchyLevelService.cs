using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;
using Microsoft.Extensions.Logging;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Changes to the card hierarchy's levels, which system admins make (Specs/CardHierarchy.md,
/// "Levels"). Reading them is the catalog's.
/// </summary>
/// <remarks>
/// A level is added anywhere above work, and the levels at and above that rank move up one to make
/// room, so their order is kept and no existing parent ends up below its children. Levels are
/// renamed but never reordered. Work (rank 0) is fixed. A level a type sits on cannot be deleted.
/// </remarks>
public sealed class HierarchyLevelService(
    ICardTypeDefinitionRepository _definitions,
    PlannerTransaction _transaction,
    IMapper _mapper,
    ILogger<HierarchyLevelService> _logger)
{
    public Task<HierarchyLevelDto> AddAsync(UpsertHierarchyLevelDto dto) => _transaction.RunAsync(async () =>
    {
        var name = ValidName(dto.Name);
        var levels = await _definitions.GetLevelsAsync();
        var top = levels.Count == 0 ? 0 : levels.Max(l => l.Rank);
        var rank = dto.Rank ?? top + 1;
        if (rank < 1)
        {
            throw new ApiErrorException(CardTypeErrors.WorkLevelFixed());
        }
        rank = System.Math.Min(rank, top + 1);

        // Highest first, so each rank moves into one already freed.
        var moving = levels.Where(l => l.Rank >= rank).OrderByDescending(l => l.Rank).ToList();
        foreach (var level in moving)
        {
            level.Rank++;
        }
        await _definitions.SaveLevelsAsync(moving);

        var plural = string.IsNullOrWhiteSpace(dto.PluralName) ? name : dto.PluralName.Trim();
        var added = await _definitions.AddLevelAsync(new HierarchyLevel { Name = name, PluralName = plural, Rank = rank });
        _logger.LogInformation("Added hierarchy level {LevelId} '{Name}' at rank {Rank}", added.Id, name, rank);
        return _mapper.Map<HierarchyLevelDto>(added);
    });

    /// <summary>
    /// Renames a level, and its plural. A seeded name or plural, once renamed, stops being shown by
    /// its translation key. Null when there is no such level.
    /// </summary>
    public async Task<HierarchyLevelDto?> RenameAsync(long id, UpsertHierarchyLevelDto dto)
    {
        var name = ValidName(dto.Name);
        var level = (await _definitions.GetLevelsAsync()).FirstOrDefault(l => l.Id == id);
        if (level is null)
        {
            return null;
        }
        var nameChanged = level.Name != name;
        var plural = string.IsNullOrWhiteSpace(dto.PluralName)
            ? (nameChanged ? name : level.PluralName)
            : dto.PluralName.Trim();
        var pluralChanged = level.PluralName != plural;
        if (nameChanged)
        {
            level.Name = name;
            level.NameKey = null;
        }
        if (pluralChanged)
        {
            level.PluralName = plural;
            level.PluralNameKey = null;
        }
        if (nameChanged || pluralChanged)
        {
            await _definitions.SaveLevelsAsync([level]);
        }
        return _mapper.Map<HierarchyLevelDto>(level);
    }

    /// <summary>
    /// False when there is no such level.
    /// </summary>
    public async Task<bool> DeleteAsync(long id)
    {
        if (id == HierarchyLevel.WorkId)
        {
            throw new ApiErrorException(CardTypeErrors.WorkLevelFixed());
        }
        var level = (await _definitions.GetLevelsAsync()).FirstOrDefault(l => l.Id == id);
        if (level is null)
        {
            return false;
        }
        if (await _definitions.AnyTypeOnLevelAsync(id))
        {
            throw new ApiErrorException(CardTypeErrors.LevelInUse());
        }
        await _definitions.RemoveLevelAsync(level);
        _logger.LogInformation("Deleted hierarchy level {LevelId}", id);
        return true;
    }

    private static string ValidName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        return trimmed.Length > 0 ? trimmed : throw new ApiErrorException(CardTypeErrors.LevelNameRequired());
    }
}
