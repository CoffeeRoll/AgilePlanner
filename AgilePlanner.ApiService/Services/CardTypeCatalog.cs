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
        if (byId.TryGetValue(cardTypeId, out var info))
        {
            return info;
        }
        // A card names its type by a key the database enforces, so this is a row gone missing:
        // answer with ordinary work, the first type there is of it, rather than fail the request.
        return byId.Values.Where(t => t.Kind == CardTypeKind.WorkItem).OrderBy(t => t.SortOrder).ThenBy(t => t.Id).FirstOrDefault()
            ?? byId.Values.First();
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
        var dtos = _mapper.Map<List<CardTypeDefinitionDto>>(builtIns.Concat(customs));

        // Hidden by this project or any above it: kept out of its pickers, and of those below.
        var hidden = await _definitions.GetHiddenAsync(chain);
        foreach (var dto in dtos)
        {
            dto.IsHidden = hidden.Any(h => h.CardTypeId == dto.Type);
            dto.HiddenHere = hidden.Any(h => h.CardTypeId == dto.Type && h.ProjectId == projectId);
        }
        return dtos;
    }

    public async Task<IReadOnlyList<CardTypeDefinitionDto>> GetBuiltInsAsync()
        => _mapper.Map<List<CardTypeDefinitionDto>>(
            (await ByIdAsync()).Values.Where(t => t.ProjectId is null).OrderBy(t => t.SortOrder).ThenBy(t => t.Id));

    public async Task<bool> SetHiddenAsync(long projectId, long typeId, bool hidden)
    {
        var visible = await GetForProjectAsync(projectId);
        if (visible.All(t => t.Type != typeId))
        {
            return false;
        }
        await _definitions.SetHiddenAsync(projectId, typeId, hidden);
        return true;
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
            Scope = dto.Scope is null ? CardTypeScope.Project : ParseScope(dto.Scope),
            RollUpCompletion = dto.RollUpCompletion ?? container,
            Plannable = dto.Plannable ?? false,
            ChildrenWithinDates = dto.ChildrenWithinDates ?? false,
            ChecklistBlocksClose = dto.ChecklistBlocksClose ?? false,
        });
        if (dto.AllowedChildTypeIds is { Count: > 0 } allowed)
        {
            var known = await ByIdAsync();
            if (allowed.Any(id => !known.ContainsKey(id)))
            {
                throw new ApiErrorException(CardTypeErrors.UnknownAllowedType());
            }
            await _definitions.ReplaceAllowedChildrenAsync(created.Id, allowed);
        }
        _byId = null; // invalidate the per-request cache
        return _mapper.Map<CardTypeDefinitionDto>(await InfoAsync(created, dto.AllowedChildTypeIds ?? []));
    }

    public async Task<CardTypeDefinitionDto?> UpdateAsync(long projectId, long typeId, UpsertCardTypeDto dto)
    {
        var def = await _definitions.GetByIdAsync(typeId);
        if (def is null || def.IsBuiltIn || def.ProjectId != projectId)
        {
            return null;
        }
        return await ApplyAsync(def, dto);
    }

    public async Task<CardTypeDefinitionDto?> UpdateBuiltInAsync(long typeId, UpsertCardTypeDto dto)
    {
        var def = await _definitions.GetByIdAsync(typeId);
        if (def is null || def.ProjectId is not null)
        {
            return null;
        }
        return await ApplyAsync(def, dto);
    }

    /// <summary>
    /// Applies an edit to a type's row: whatever the request sets, and nothing it leaves null.
    /// </summary>
    private async Task<CardTypeDefinitionDto> ApplyAsync(CardTypeDefinition def, UpsertCardTypeDto dto)
    {
        var name = (dto.Name ?? "").Trim();
        if (name != def.Name)
        {
            def.Name = name;
            def.NameKey = null; // a seeded type renamed shows its new name, not its translation
        }
        if (dto.Color is not null)
        {
            def.Color = NormalizeColor(dto.Color);
        }
        if (dto.LevelId is long levelId && levelId != def.LevelId)
        {
            await CheckLevelChangeAsync(def, levelId);
            def.LevelId = levelId;
            def.TimelineMarker = false;
        }
        if (dto.Scope is not null)
        {
            def.Scope = ParseScope(dto.Scope);
        }
        def.Plannable = dto.Plannable ?? def.Plannable;
        def.RollUpCompletion = dto.RollUpCompletion ?? def.RollUpCompletion;
        def.ChildrenWithinDates = dto.ChildrenWithinDates ?? def.ChildrenWithinDates;
        def.ChecklistBlocksClose = dto.ChecklistBlocksClose ?? def.ChecklistBlocksClose;
        def.IsRetired = dto.IsRetired ?? def.IsRetired;
        await _definitions.UpdateAsync(def);

        if (dto.AllowedChildTypeIds is { } allowed)
        {
            var known = await ByIdAsync();
            if (allowed.Any(id => !known.ContainsKey(id)))
            {
                throw new ApiErrorException(CardTypeErrors.UnknownAllowedType());
            }
            await _definitions.ReplaceAllowedChildrenAsync(def.Id, allowed);
        }

        _byId = null;
        return _mapper.Map<CardTypeDefinitionDto>(await ResolveAsync(def.Id));
    }

    /// <summary>
    /// Refuses a level change that would move a type's cards on or off boards, or put a card under
    /// a parent no higher than it (Specs/CardHierarchy.md, "One parent").
    /// </summary>
    private async Task CheckLevelChangeAsync(CardTypeDefinition def, long levelId)
    {
        var levels = await LevelsAsync();
        var level = levels.FirstOrDefault(l => l.Id == levelId)
            ?? throw new ApiErrorException(CardTypeErrors.UnknownLevel());
        var cards = await _cards.GetOfTypeAsync(def.Id);
        if (cards.Count == 0)
        {
            return;
        }

        var current = await ResolveAsync(def.Id);
        var wasWork = current.Kind == CardTypeKind.WorkItem;
        if (current.Kind == CardTypeKind.Marker || wasWork != (level.Rank == 0))
        {
            throw new ApiErrorException(CardTypeErrors.KindChangeMovesCards());
        }

        var broken = 0;
        var parents = (await _cards.GetByIdsAsync(cards.Where(c => c.ParentId.HasValue).Select(c => c.ParentId!.Value).Distinct().ToList()))
            .ToDictionary(p => p.Id);
        foreach (var card in cards)
        {
            if (card.ParentId is long parentId && parents.TryGetValue(parentId, out var parent)
                && (await ResolveAsync(parent.CardTypeId)).Level is int parentRank
                && !CardHierarchy.RanksFit(level.Rank, parentRank, Place(card, parent)))
            {
                broken++;
            }
        }
        var byId = cards.ToDictionary(c => c.Id);
        foreach (var child in await _cards.GetByParentIdsAsync(byId.Keys.ToList()))
        {
            if ((await ResolveAsync(child.CardTypeId)).Level is int childRank
                && !CardHierarchy.RanksFit(childRank, level.Rank, Place(child, byId[child.ParentId!.Value])))
            {
                broken++;
            }
        }
        if (broken > 0)
        {
            throw new ApiErrorException(CardTypeErrors.LevelBreaksPairs(broken));
        }

        // A parent is only ever in the child's project or the program above it.
        static ParentPlace Place(Card child, Card parent) =>
            child.ProjectId == parent.ProjectId ? ParentPlace.SameProject : ParentPlace.ParentProgram;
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
    /// What a new row does, read from the row itself and the list it was given, rather than from
    /// the cache (a test database hands out the id 0 that a built-in has).
    /// </summary>
    private async Task<CardTypeInfo> InfoAsync(CardTypeDefinition row, IReadOnlyList<long> allowed)
    {
        var level = row.LevelId is long levelId ? (await LevelsAsync()).FirstOrDefault(l => l.Id == levelId) : null;
        return row.ToInfo(level, allowed);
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

    private static CardTypeScope ParseScope(string scope) =>
        Enum.TryParse<CardTypeScope>(scope, ignoreCase: true, out var s) && Enum.IsDefined(s)
            ? s
            : throw new ApiErrorException(CardTypeErrors.UnknownScope(scope));

    private static string NormalizeColor(string? color)
    {
        var c = (color ?? "").Trim();
        return c.Length == 0 ? "#757575" : c;
    }
}
