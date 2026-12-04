using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;
using Microsoft.AspNetCore.Http;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Dependencies;

/// <summary>
/// The dependency graph of a scope: its cards, the links touching them, the cards at the other
/// end of those links, the sprints they are planned in with the project's other open sprints, and
/// the problems (Specs/DependencyGraph.md).
/// </summary>
/// <remarks>
/// Links cross projects. A card in a project the caller cannot see is left out with its links,
/// as <c>GET cardlinks</c> does, through the same kind of delegate so the web identity never
/// enters the service.
/// </remarks>
public sealed class DependencyGraphService(
    ICardRepository _cards,
    ICardLinkRepository _links,
    ISprintRepository _sprints,
    IProjectRepository _projects,
    IUserRepository _users,
    ICardTypeCatalog _cardTypes,
    ILinkTypeService _linkTypes,
    IMapper _mapper) : IDependencyGraphService
{
    public const string CardScope = "card";
    public const string SprintScope = "sprint";
    public const string ContainerScope = "container";
    public const string BacklogScope = "backlog";
    public const string AllScope = "all";

    /// <summary>
    /// The most cards in scope with links that one graph draws; past it, the most linked stay.
    /// </summary>
    public const int GraphLimit = 400;

    /// <summary>
    /// The most cards in scope without links that one side list holds.
    /// </summary>
    public const int ListLimit = 500;

    public const int DefaultDepth = 2;
    public const int MaxDepth = 3;

    /// <summary>
    /// What a graph is built from before it is turned into DTOs.
    /// </summary>
    private sealed record Gathered(
        List<Card> InScope,
        List<Card> Others,
        List<CardLink> Links,
        Dictionary<long, int> HiddenLinks,
        int LinkedTotal,
        int ListedTotal,
        bool Truncated);

    public async Task<DependencyGraphDto> GetAsync(
        long projectId, string? scope, long? id, int? depth, Func<long, Task<bool>> canAccessProject)
    {
        var visible = Visibility(projectId, canAccessProject);
        var scopeDto = new DependencyScopeDto { Kind = scope ?? string.Empty, Id = id };
        Gathered gathered;
        switch (scope)
        {
            case SprintScope:
            {
                var sprint = id is long sprintId ? await _sprints.GetByIdAsync(sprintId) : null;
                if (sprint is null || sprint.ProjectId != projectId)
                {
                    throw NotFound();
                }
                scopeDto.Title = sprint.Name;
                gathered = await GatherAsync(await _cards.GetBySprintAsync(sprint.Id), visible, closed: false);
                break;
            }
            case ContainerScope:
            {
                var container = await CardInProjectAsync(projectId, id);
                scopeDto.Title = container.Title;
                gathered = await GatherAsync(await DescendantsAsync(container), visible, closed: false);
                break;
            }
            case BacklogScope:
                scopeDto.Id = null;
                gathered = await GatherAsync(await OpenBacklogAsync(projectId), visible, closed: false);
                break;
            case AllScope:
                scopeDto.Id = null;
                gathered = await GatherAsync(
                    [.. await OpenBacklogAsync(projectId), .. (await OpenSprintsAsync(projectId)).Cards],
                    visible, closed: false);
                break;
            case CardScope:
            {
                var card = await CardInProjectAsync(projectId, id);
                var reach = Math.Clamp(depth ?? DefaultDepth, 1, MaxDepth);
                scopeDto.Title = card.Title;
                scopeDto.Depth = reach;
                gathered = await GatherAsync(await NeighbourhoodAsync(card, reach, visible), visible, closed: true);
                break;
            }
            default:
                throw new ApiErrorException(DependencyErrors.BadScope());
        }

        var graph = await ToDtoAsync(gathered, projectId);
        graph.Scope = scopeDto;
        var orderTypes = await _linkTypes.GetOrderTypeIdsAsync();
        graph.Problems = DependencyChecks.Find(graph.Cards, graph.Links, graph.Sprints, orderTypes);
        if (scope == SprintScope)
        {
            graph.LongestChain = DependencyChecks.LongestChain(id!.Value, graph.Cards, graph.Links, orderTypes);
        }
        return graph;
    }

    public async Task<IReadOnlyList<DependencyProblemCountDto>> GetProblemCountsAsync(
        long projectId, Func<long, Task<bool>> canAccessProject)
    {
        var (open, inSprints) = await OpenSprintsAsync(projectId);
        var graph = await ToDtoAsync(
            await GatherAsync(inSprints, Visibility(projectId, canAccessProject), closed: false, limit: false), projectId);
        var problems = DependencyChecks.Find(graph.Cards, graph.Links, graph.Sprints, await _linkTypes.GetOrderTypeIdsAsync());
        var sprintOf = graph.Cards.ToDictionary(c => c.Id, c => c.SprintId);
        var counts = open.ToDictionary(s => s.Id, s => new DependencyProblemCountDto { SprintId = s.Id });
        foreach (var problem in problems)
        {
            // A problem counts on every sprint it touches: moving either card can fix it.
            foreach (var sprintId in problem.CardIds.Select(c => sprintOf.GetValueOrDefault(c)).OfType<long>().Distinct())
            {
                if (!counts.TryGetValue(sprintId, out var count))
                {
                    continue;
                }
                if (problem.Severity == DependencyChecks.Error)
                {
                    count.Errors++;
                }
                else
                {
                    count.Warnings++;
                }
            }
        }
        return counts.Values.Where(c => c.Errors + c.Warnings > 0).ToList();
    }

    private static ApiErrorException NotFound() => new(DependencyErrors.ScopeNotFound(), StatusCodes.Status404NotFound);

    private async Task<Card> CardInProjectAsync(long projectId, long? id)
    {
        var card = id is long cardId ? await _cards.GetByIdAsync(cardId) : null;
        if (card is null || card.ProjectId != projectId)
        {
            throw NotFound();
        }
        return card;
    }

    /// <summary>
    /// Whether a project's cards can be shown, asked once per project. The project the graph is
    /// for was checked by the controller.
    /// </summary>
    private static Func<long, Task<bool>> Visibility(long projectId, Func<long, Task<bool>> canAccessProject)
    {
        var known = new Dictionary<long, bool> { [projectId] = true };
        return async id =>
        {
            if (!known.TryGetValue(id, out var allowed))
            {
                allowed = await canAccessProject(id);
                known[id] = allowed;
            }
            return allowed;
        };
    }

    /// <summary>
    /// The project's open work in no sprint.
    /// </summary>
    private async Task<List<Card>> OpenBacklogAsync(long projectId)
        => (await _cards.GetBacklogByProjectAsync(projectId)).Where(c => c.CompletedAt == null).ToList();

    /// <summary>
    /// The project's active and planned sprints, and every card planned in them, done or not.
    /// </summary>
    private async Task<(List<Sprint> Sprints, List<Card> Cards)> OpenSprintsAsync(long projectId)
    {
        var open = (await _sprints.GetByProjectAsync(projectId))
            .Where(s => s.Status != SprintStatus.Completed)
            .ToList();
        var cards = new List<Card>();
        foreach (var sprint in open)
        {
            cards.AddRange(await _cards.GetBySprintAsync(sprint.Id));
        }
        return (open, cards);
    }

    /// <summary>
    /// Every card under a container, at any depth.
    /// </summary>
    private async Task<List<Card>> DescendantsAsync(Card container)
    {
        var found = new List<Card>();
        var seen = new HashSet<long> { container.Id };
        var level = new List<long> { container.Id };
        while (level.Count > 0)
        {
            var children = (await _cards.GetByParentIdsAsync(level)).Where(c => seen.Add(c.Id)).ToList();
            found.AddRange(children);
            level = children.Select(c => c.Id).ToList();
        }
        return found;
    }

    /// <summary>
    /// A card and every visible card within <paramref name="depth"/> links of it, in either
    /// direction, over any type.
    /// </summary>
    private async Task<List<Card>> NeighbourhoodAsync(Card card, int depth, Func<long, Task<bool>> visible)
    {
        var reached = new Dictionary<long, Card> { [card.Id] = card };
        var frontier = new List<long> { card.Id };
        for (var step = 0; step < depth && frontier.Count > 0; step++)
        {
            var links = await _links.GetForCardsAsync(frontier);
            var nextIds = links
                .SelectMany(l => new[] { l.SourceCardId, l.TargetCardId })
                .Where(i => !reached.ContainsKey(i))
                .Distinct()
                .ToList();
            frontier = [];
            foreach (var next in await _cards.GetByIdsAsync(nextIds))
            {
                if (await visible(next.ProjectId))
                {
                    reached[next.Id] = next;
                    frontier.Add(next.Id);
                }
            }
        }
        return reached.Values.ToList();
    }

    /// <summary>
    /// The links touching the cards in scope and the cards at their other ends, with visibility
    /// and the limits applied. A closed scope (a card's neighbourhood) has no outside cards: a link
    /// leaving it is counted on its card as hidden instead.
    /// </summary>
    private async Task<Gathered> GatherAsync(
        IReadOnlyList<Card> inScope, Func<long, Task<bool>> visible, bool closed, bool limit = true)
    {
        var scopeIds = inScope.Select(c => c.Id).ToHashSet();
        var links = (await _links.GetForCardsAsync(scopeIds)).ToList();
        var otherIds = links
            .SelectMany(l => new[] { l.SourceCardId, l.TargetCardId })
            .Where(i => !scopeIds.Contains(i))
            .Distinct()
            .ToList();
        var others = new Dictionary<long, Card>();
        foreach (var other in await _cards.GetByIdsAsync(otherIds))
        {
            if (await visible(other.ProjectId))
            {
                others[other.Id] = other;
            }
        }

        var hidden = new Dictionary<long, int>();
        void Hide(long cardId) => hidden[cardId] = hidden.GetValueOrDefault(cardId) + 1;

        // A link to a card that is gone or cannot be seen is left out, as GET cardlinks does. In a
        // closed scope a link to a visible card outside it is past the edge: hidden, and counted.
        links = links.Where(l =>
        {
            var sourceIn = scopeIds.Contains(l.SourceCardId);
            var targetIn = scopeIds.Contains(l.TargetCardId);
            if (sourceIn && targetIn)
            {
                return true;
            }
            var outside = sourceIn ? l.TargetCardId : l.SourceCardId;
            if (!others.ContainsKey(outside))
            {
                return false;
            }
            if (closed)
            {
                Hide(sourceIn ? l.SourceCardId : l.TargetCardId);
                return false;
            }
            return true;
        }).ToList();

        var linkCount = new Dictionary<long, int>();
        foreach (var link in links)
        {
            linkCount[link.SourceCardId] = linkCount.GetValueOrDefault(link.SourceCardId) + 1;
            linkCount[link.TargetCardId] = linkCount.GetValueOrDefault(link.TargetCardId) + 1;
        }
        var linked = inScope.Where(c => linkCount.ContainsKey(c.Id)).ToList();
        var listed = inScope.Where(c => !linkCount.ContainsKey(c.Id)).ToList();
        var linkedTotal = linked.Count;
        var listedTotal = listed.Count;
        var truncated = false;

        if (limit && linked.Count > GraphLimit)
        {
            // The graph keeps the cards with the most links, ties in planning order.
            var keep = linked
                .Select((c, i) => (Card: c, Order: i))
                .OrderByDescending(x => linkCount[x.Card.Id])
                .ThenBy(x => x.Order)
                .Take(GraphLimit)
                .Select(x => x.Card.Id)
                .ToHashSet();
            foreach (var link in links.Where(l => !keep.Contains(l.SourceCardId) && !keep.Contains(l.TargetCardId)))
            {
                Hide(link.SourceCardId);
                Hide(link.TargetCardId);
            }
            links = links.Where(l => keep.Contains(l.SourceCardId) || keep.Contains(l.TargetCardId)).ToList();
            truncated = true;
        }
        if (limit && listed.Count > ListLimit)
        {
            listed = listed.Take(ListLimit).ToList();
            truncated = true;
        }

        var drawn = links.SelectMany(l => new[] { l.SourceCardId, l.TargetCardId }).ToHashSet();
        var cardsInScope = inScope.Where(c => drawn.Contains(c.Id)).Concat(listed).ToList();
        return new Gathered(
            cardsInScope,
            others.Values.Where(c => drawn.Contains(c.Id)).ToList(),
            links,
            hidden,
            linkedTotal,
            listedTotal,
            truncated);
    }

    /// <summary>
    /// The graph's DTOs. Its sprints are every sprint a card is planned in, and each of the
    /// project's own sprints that is not completed, so a card can be planned into an empty one.
    /// </summary>
    private async Task<DependencyGraphDto> ToDtoAsync(Gathered gathered, long projectId)
    {
        var all = gathered.InScope.Concat(gathered.Others).ToList();
        var byId = all.ToDictionary(c => c.Id);
        var projectIds = all.Select(c => c.ProjectId).Append(projectId).Distinct().ToList();
        var keys = (await _projects.GetByIdsAsync(projectIds)).ToDictionary(p => p.Id, p => p.Key);
        var parentIds = all.Where(c => c.ParentId.HasValue).Select(c => c.ParentId!.Value).Distinct().ToList();
        var parents = (await _cards.GetByIdsAsync(parentIds)).ToDictionary(c => c.Id);
        var assigneeIds = all.Where(c => c.AssignedUserId.HasValue).Select(c => c.AssignedUserId!.Value).Distinct().ToList();
        var names = (await _users.GetByIdsAsync(assigneeIds)).ToDictionary(u => u.Id, u => DisplayName(u.FirstName, u.LastName, u.Username));
        var linkedIds = gathered.Links.SelectMany(l => new[] { l.SourceCardId, l.TargetCardId }).ToHashSet();
        var inScopeIds = gathered.InScope.Select(c => c.Id).ToHashSet();

        var cards = new List<DependencyCardDto>();
        foreach (var card in all)
        {
            var dto = _mapper.Map<DependencyCardDto>(card);
            var type = await _cardTypes.ResolveAsync(card.CardTypeId);
            dto.Ref = Ref(keys, card);
            dto.TypeName = type.Name;
            dto.TypeNameKey = type.NameKey;
            dto.TypeColor = type.Color;
            dto.LevelRank = type.LevelRank;
            dto.ParentTitle = card.ParentId is long parentId ? parents.GetValueOrDefault(parentId)?.Title : null;
            dto.AssignedUserName = card.AssignedUserId is Guid userId ? names.GetValueOrDefault(userId) : null;
            dto.InScope = inScopeIds.Contains(card.Id);
            dto.Listed = dto.InScope && !linkedIds.Contains(card.Id);
            dto.HiddenLinks = gathered.HiddenLinks.GetValueOrDefault(card.Id);
            cards.Add(dto);
        }

        var links = new List<CardLinkDto>();
        foreach (var link in gathered.Links)
        {
            var dto = _mapper.Map<CardLinkDto>(link);
            dto.SourceRef = Ref(keys, byId[link.SourceCardId]);
            dto.SourceTitle = byId[link.SourceCardId].Title;
            dto.TargetRef = Ref(keys, byId[link.TargetCardId]);
            dto.TargetTitle = byId[link.TargetCardId].Title;
            links.Add(dto);
        }

        var sprintIds = all.Where(c => c.SprintId.HasValue).Select(c => c.SprintId!.Value).ToHashSet();
        var sprints = new List<DependencySprintDto>();
        foreach (var project in (await _sprints.GetByProjectIdsAsync(projectIds)).GroupBy(s => s.ProjectId))
        {
            var ordinal = 0;
            foreach (var sprint in InSprintOrder(project))
            {
                if (sprintIds.Contains(sprint.Id) || (sprint.ProjectId == projectId && sprint.Status != SprintStatus.Completed))
                {
                    var dto = _mapper.Map<DependencySprintDto>(sprint);
                    dto.ProjectKey = keys.GetValueOrDefault(sprint.ProjectId, string.Empty);
                    dto.Ordinal = ordinal;
                    sprints.Add(dto);
                }
                ordinal++;
            }
        }

        return new DependencyGraphDto
        {
            Cards = cards,
            Links = links,
            Sprints = sprints,
            LinkedTotal = gathered.LinkedTotal,
            ListedTotal = gathered.ListedTotal,
            Truncated = gathered.Truncated,
        };
    }

    /// <summary>
    /// A project's sprints in the order the checks compare them by: completed, then active, then
    /// planned, each by start date with undated ones last, then by creation.
    /// </summary>
    public static IEnumerable<Sprint> InSprintOrder(IEnumerable<Sprint> sprints) => sprints
        .OrderBy(s => s.Status switch
        {
            SprintStatus.Completed => 0,
            SprintStatus.Active => 1,
            _ => 2,
        })
        .ThenBy(s => s.StartDate is null)
        .ThenBy(s => s.StartDate)
        .ThenBy(s => s.Id);

    private static string Ref(IReadOnlyDictionary<long, string> keys, Card card)
        => $"{keys.GetValueOrDefault(card.ProjectId, string.Empty)}-{card.Number}";

    private static string DisplayName(string? first, string? last, string username)
    {
        var full = $"{first} {last}".Trim();
        return string.IsNullOrWhiteSpace(full) ? username : full;
    }
}
