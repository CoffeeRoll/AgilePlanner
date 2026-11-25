using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Resolves what a card type does and serves the per-project effective type list and the
/// hierarchy's levels. Also owns custom-type CRUD.
/// </summary>
/// <remarks>
/// Every type is a row, built-ins included, and every row is read once per request, with the levels
/// and the allowed-children lists. A database that has no row for a built-in (a test's in-memory
/// one, which the migrations never seeded) reads that built-in's seed from code instead, so both
/// answer the same.
/// </remarks>
public class CardTypeCatalog(
    ICardTypeDefinitionRepository _definitions,
    ICardRepository _cards,
    ProjectGraphCache _projectGraph,
    IMapper _mapper) : ICardTypeCatalog
{
    private IReadOnlyList<HierarchyLevel>? _levels;
    private Dictionary<long, CardTypeInfo>? _byId;

    private async Task<IReadOnlyList<HierarchyLevel>> LevelsAsync()
    {
        if (_levels is null)
        {
            var stored = await _definitions.GetLevelsAsync();
            _levels = stored.Count > 0 ? stored : BuiltInHierarchyLevels.All;
        }
        return _levels;
    }

    private async Task<Dictionary<long, CardTypeInfo>> ByIdAsync()
    {
        if (_byId is not null)
        {
            return _byId;
        }

        var levels = (await LevelsAsync()).ToDictionary(l => l.Id);
        var rows = (await _definitions.GetAllAsync()).ToList();
        var allowed = (await _definitions.GetAllowedChildrenAsync()).ToList();
        var stored = rows.Select(r => r.Id).ToHashSet();
        foreach (var seed in BuiltInCardTypes.Rows.Where(r => !stored.Contains(r.Id)))
        {
            rows.Add(seed);
            allowed.AddRange(BuiltInCardTypes.AllowedChildren.Where(a => a.ParentTypeId == seed.Id));
        }

        _byId = rows.ToDictionary(
            r => r.Id,
            r => r.ToInfo(
                r.LevelId is long levelId ? levels.GetValueOrDefault(levelId) : null,
                allowed.Where(a => a.ParentTypeId == r.Id).Select(a => a.ChildTypeId).ToList()));
        return _byId;
    }

    public async Task<CardTypeInfo> ResolveAsync(long cardTypeId)
    {
        var byId = await ByIdAsync();
        return byId.TryGetValue(cardTypeId, out var info) ? info : BuiltInCardTypes.For(CardType.Task);
    }

    public async Task<bool> IsSchedulableAsync(long cardTypeId) => (await ResolveAsync(cardTypeId)).Schedulable;

    public async Task<bool> IsMarkerAsync(long cardTypeId) => (await ResolveAsync(cardTypeId)).TimelineMarker;

    public async Task<bool> CanContainChildrenAsync(long cardTypeId) => (await ResolveAsync(cardTypeId)).CanContainChildren;

    public async Task<bool> RollsUpCompletionAsync(long cardTypeId) => (await ResolveAsync(cardTypeId)).RollUpCompletion;

    public async Task<IReadOnlyList<CardTypeDefinitionDto>> GetForProjectAsync(long projectId)
    {
        var all = await _projectGraph.GetAsync();
        var chain = ProjectHierarchy.AncestorChain(projectId, all).ToHashSet();
        var types = (await ByIdAsync()).Values;

        var builtIns = types.Where(t => t.ProjectId is null).OrderBy(t => t.SortOrder).ThenBy(t => t.Id);
        var customs = types
            .Where(t => t.ProjectId is long pid && chain.Contains(pid))
            .OrderBy(t => t.SortOrder)
            .ThenBy(t => t.Name);
        return _mapper.Map<List<CardTypeDefinitionDto>>(builtIns.Concat(customs));
    }

    public async Task<IReadOnlyList<HierarchyLevelDto>> GetLevelsAsync()
        => _mapper.Map<List<HierarchyLevelDto>>(await LevelsAsync());

    public async Task<CardTypeDefinitionDto> CreateAsync(long projectId, UpsertCardTypeDto dto)
    {
        var kind = ParseKind(dto.Kind);
        var levelId = await LevelForAsync(kind, dto.LevelId);
        var container = levelId is long id && id != HierarchyLevel.WorkId;
        var created = await _definitions.AddAsync(new CardTypeDefinition
        {
            ProjectId = projectId,
            Name = (dto.Name ?? "").Trim(),
            Color = NormalizeColor(dto.Color),
            IsBuiltIn = false,
            SortOrder = 0,
            LevelId = levelId,
            TimelineMarker = levelId is null,
            Scope = CardTypeScope.Project,
            RollUpCompletion = container,
            ChecklistBlocksClose = dto.ChecklistBlocksClose ?? false,
        });
        _byId = null; // invalidate the per-request cache
        return _mapper.Map<CardTypeDefinitionDto>(await InfoAsync(created));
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
        def.ChecklistBlocksClose = dto.ChecklistBlocksClose ?? def.ChecklistBlocksClose;
        await _definitions.UpdateAsync(def);
        _byId = null;
        return _mapper.Map<CardTypeDefinitionDto>(await InfoAsync(def));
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
        _byId = null;
        return CardTypeDeleteResult.Deleted;
    }

    /// <summary>
    /// What a custom row does, read from the row itself: a custom type holds whatever is lower,
    /// since only a system admin sets an allowed-children list.
    /// </summary>
    private async Task<CardTypeInfo> InfoAsync(CardTypeDefinition row)
    {
        var level = row.LevelId is long levelId ? (await LevelsAsync()).FirstOrDefault(l => l.Id == levelId) : null;
        return row.ToInfo(level, []);
    }

    /// <summary>
    /// The level a new type sits on: the one asked for, or else the one its kind implies. Work sits
    /// on the work level, a marker on none, and a container on the lowest level above work.
    /// </summary>
    private async Task<long?> LevelForAsync(CardTypeKind kind, long? asked)
    {
        var levels = await LevelsAsync();
        if (asked is long levelId)
        {
            if (levels.All(l => l.Id != levelId))
            {
                throw new ApiErrorException(CardTypeErrors.UnknownLevel());
            }
            return levelId;
        }
        return kind switch
        {
            CardTypeKind.Marker => null,
            CardTypeKind.Container => levels.Where(l => l.Rank > 0).OrderBy(l => l.Rank).FirstOrDefault()?.Id
                ?? throw new ApiErrorException(CardTypeErrors.UnknownLevel()),
            _ => HierarchyLevel.WorkId,
        };
    }

    private static CardTypeKind ParseKind(string? kind) =>
        Enum.TryParse<CardTypeKind>(kind, ignoreCase: true, out var k) ? k : CardTypeKind.WorkItem;

    private static string NormalizeColor(string? color)
    {
        var c = (color ?? "").Trim();
        return c.Length == 0 ? "#757575" : c;
    }
}
