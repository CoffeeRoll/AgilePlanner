using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Resolves card-type capabilities and serves the per-project effective type list. Built-ins come
/// from <see cref="BuiltInCardTypes"/> (no DB hit); custom types come from the definition rows,
/// cached for the request. Also owns custom-type CRUD.
/// </summary>
public class CardTypeCatalog(
    ICardTypeDefinitionRepository _definitions,
    ICardRepository _cards,
    ProjectGraphCache _projectGraph) : ICardTypeCatalog
{
    // Custom types (by id), loaded once per request. Built-in cards never touch this.
    private Dictionary<long, CardTypeInfo>? _customById;

    private async Task<Dictionary<long, CardTypeInfo>> CustomsByIdAsync()
        => _customById ??= (await _definitions.GetCustomAsync()).ToDictionary(d => d.Id, d => d.ToInfo());

    public async Task<CardTypeInfo> ResolveAsync(long cardTypeId)
    {
        if (BuiltInCardTypes.For(cardTypeId) is { } builtIn)
        {
            return builtIn;
        }
        var customs = await CustomsByIdAsync();
        return customs.TryGetValue(cardTypeId, out var info) ? info : BuiltInCardTypes.For(CardType.Task);
    }

    public async Task<bool> IsSchedulableAsync(long cardTypeId) => (await ResolveAsync(cardTypeId)).Schedulable;

    public async Task<bool> IsMarkerAsync(long cardTypeId) => (await ResolveAsync(cardTypeId)).TimelineMarker;

    public async Task<bool> CanContainChildrenAsync(long cardTypeId) => (await ResolveAsync(cardTypeId)).CanContainChildren;

    public async Task<bool> RollsUpCompletionAsync(long cardTypeId) => (await ResolveAsync(cardTypeId)).RollUpCompletion;

    public async Task<IReadOnlyList<CardTypeDefinitionDto>> GetForProjectAsync(long projectId)
    {
        var all = await _projectGraph.GetAsync();
        var chain = ProjectHierarchy.AncestorChain(projectId, all).ToHashSet();
        var customs = (await _definitions.GetCustomAsync())
            .Where(t => t.ProjectId is long pid && chain.Contains(pid))
            .OrderBy(t => t.SortOrder)
            .ThenBy(t => t.Name)
            .Select(t => t.ToInfo());

        return BuiltInCardTypes.All.Concat(customs).Select(ToDto).ToList();
    }

    public async Task<CardTypeDefinitionDto> CreateAsync(long projectId, UpsertCardTypeDto dto)
    {
        var kind = ParseKind(dto.Kind);
        var (schedulable, marker, canContain, rollUp, level) = CardTypeDefinition.Defaults(kind);
        var created = await _definitions.AddAsync(new CardTypeDefinition
        {
            ProjectId = projectId,
            Name = (dto.Name ?? "").Trim(),
            Color = NormalizeColor(dto.Color),
            Kind = kind,
            IsBuiltIn = false,
            SortOrder = 0,
            Schedulable = schedulable,
            TimelineMarker = marker,
            CanContainChildren = canContain,
            RollUpCompletion = rollUp,
            Level = level,
        });
        _customById = null; // invalidate the per-request cache
        return ToDto(created.ToInfo());
    }

    public async Task<CardTypeDefinitionDto?> UpdateAsync(long projectId, long typeId, UpsertCardTypeDto dto)
    {
        var def = await _definitions.GetByIdAsync(typeId);
        if (def is null || def.IsBuiltIn || def.ProjectId != projectId)
        {
            return null;
        }
        def.Name = (dto.Name ?? "").Trim();
        def.Color = NormalizeColor(dto.Color);
        var updated = await _definitions.UpdateAsync(def);
        _customById = null;
        return ToDto(updated.ToInfo());
    }

    public async Task<CardTypeDeleteResult> DeleteAsync(long projectId, long typeId)
    {
        var def = await _definitions.GetByIdAsync(typeId);
        if (def is null || def.ProjectId != projectId)
        {
            return CardTypeDeleteResult.NotFound;
        }
        if (def.IsBuiltIn)
        {
            return CardTypeDeleteResult.BuiltIn;
        }
        if (await _cards.AnyOfTypeAsync(typeId))
        {
            return CardTypeDeleteResult.InUse;
        }
        await _definitions.RemoveAsync(def);
        _customById = null;
        return CardTypeDeleteResult.Deleted;
    }

    private static CardTypeKind ParseKind(string? kind) =>
        Enum.TryParse<CardTypeKind>(kind, ignoreCase: true, out var k) ? k : CardTypeKind.WorkItem;

    private static string NormalizeColor(string? color)
    {
        var c = (color ?? "").Trim();
        return c.Length == 0 ? "#757575" : c;
    }

    private static CardTypeDefinitionDto ToDto(CardTypeInfo t) => new()
    {
        Type = (int)t.Id,
        Name = t.Name,
        Color = t.Color,
        Kind = t.Kind.ToString(),
        IsBuiltIn = t.IsBuiltIn,
        Schedulable = t.Schedulable,
        TimelineMarker = t.TimelineMarker,
        CanContainChildren = t.CanContainChildren,
        RollUpCompletion = t.RollUpCompletion,
        Level = t.Level,
    };
}
