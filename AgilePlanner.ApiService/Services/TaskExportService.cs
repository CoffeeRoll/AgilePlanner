using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Repositories.Search;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AutoMapper;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Builds a portable document from a set of work items (Specs/ImportExport.md).
/// </summary>
/// <remarks>
/// One rule governs everything here: <b>nothing in the document refers to a database id.</b> A card
/// type travels as its name, a state as its name, an assignee as their email, a sprint as its name,
/// and everything internal - parents, epics, links - as a <c>ref</c> that means something only
/// inside this file. That is what makes an export from one project importable into another, and it
/// is also what makes the file reviewable before anyone trusts it.
///
/// The corollary is that a reference which cannot be expressed that way does not travel. Internal
/// resource nodes (<c>agileplanner://card/42</c>) are database ids wearing a URI, so they are left
/// out; external ones are kept exactly as they are, because a URL is portable by nature.
/// </remarks>
public class TaskExportService(
    ICardRepository _cards,
    IProjectRepository _projects,
    ISprintRepository _sprints,
    ICommentRepository _comments,
    IChecklistRepository _checklists,
    ICardLinkRepository _cardLinks,
    ILinkTypeRepository _linkTypes,
    IUserRepository _users,
    IResourceRepository _resources,
    ICardTypeCatalog _cardTypes,
    PluginStateCatalog _pluginState,
    IMapper _mapper) : ITaskExportService
{
    /// <summary>
    /// Internal graph nodes address rows in THIS database. Exporting one would put an id
    /// in a file whose whole premise is that it holds none.
    /// </summary>
    private const string InternalUriScheme = "agileplanner://";

    public async Task<TaskExportCountDto> CountAsync(TaskExportScope scope)
    {
        var count = scope.Kind == TaskExportScopeKind.Query && scope.Search is not null
            ? (await _cards.QueryAsync(Unpaged(scope.Search))).Total
            : (await CollectAsync(scope)).Count;

        return new TaskExportCountDto
        {
            Count = count,
            Limit = TaskTransferLimits.MaxItems,
            WithinLimit = count <= TaskTransferLimits.MaxItems,
        };
    }

    public async Task<TaskExportDocument> ExportAsync(TaskExportScope scope, TaskExportOptionsDto options)
    {
        var project = await _projects.GetByIdAsync(scope.ProjectId)
            ?? throw new ApiErrorException(TransferErrors.ProjectGone());

        var cards = await CollectAsync(scope);
        if (cards.Count > TaskTransferLimits.MaxItems)
        {
            throw new ApiErrorException(TransferErrors.TooManyToExport(cards.Count, TaskTransferLimits.MaxItems));
        }

        var minimal = IsMinimal(options.Mode);
        var document = new TaskExportDocument
        {
            ExportedAt = DateTime.UtcNow,
            ExportedFrom = new ExportOriginDto { ProjectKey = project.Key, ProjectName = project.Name },
            Mode = minimal ? "minimal" : "full",
        };
        if (cards.Count == 0)
        {
            return document;
        }

        var cardIds = cards.Select(c => c.Id).ToList();
        var refById = cards.ToDictionary(c => c.Id, c => $"{project.Key}-{c.Number}");

        // Everything the items below refer to, gathered once. Each of these is a natural key the
        // importer resolves against its own project.
        var typesById = await ResolveTypesAsync(cards);
        List<(long SourceCardId, ExportLinkDto Link)> links =
            options.Links ? await CollectLinksAsync(cardIds, refById) : [];
        IReadOnlyDictionary<long, IReadOnlyList<CardComment>> comments = !minimal && options.Comments
            ? await _comments.GetByCardsAsync(cardIds)
            : new Dictionary<long, IReadOnlyList<CardComment>>();
        IReadOnlyDictionary<long, IReadOnlyList<CardChecklistItem>> checklists = minimal
            ? new Dictionary<long, IReadOnlyList<CardChecklistItem>>()
            : await _checklists.GetByCardsAsync(cardIds);
        Dictionary<long, List<ExportResourceDto>> resources =
            !minimal && options.Resources ? await CollectResourcesAsync(project.Id, cardIds) : [];
        Dictionary<Guid, string> assignees = minimal ? [] : await EmailsAsync(cards);
        Dictionary<long, string> sprints = minimal ? [] : await SprintNamesAsync(project.Id, cards);

        document.Items = cards
            .Select(card => BuildItem(
                card, refById, typesById, minimal, options,
                links, comments, checklists, resources, assignees, sprints))
            .ToList();

        document.Definitions = new ExportDefinitionsDto
        {
            CardTypes = typesById.Values
                .DistinctBy(t => t.Name)
                .Select(_mapper.Map<ExportCardTypeDto>)
                .ToList(),
            WorkflowStates = minimal ? [] : StatesUsedBy(cards),
            Sprints = minimal ? [] : await SprintDefinitionsAsync(project.Id, sprints.Values),
            LinkTypes = links.Count == 0 ? [] : await LinkTypeDefinitionsAsync(links),
        };

        if (!minimal && options.PluginData)
        {
            document.Plugins = [.. _pluginState.Describe(
                project.Id,
                document.Items.SelectMany(i => i.PluginState.Keys).Distinct().ToList())];
        }

        return document;
    }

    // ---- collecting ----

    /// <summary>
    /// The cards a scope covers, in the order the UI shows them.
    /// </summary>
    private async Task<IReadOnlyList<Card>> CollectAsync(TaskExportScope scope) => scope.Kind switch
    {
        TaskExportScopeKind.Backlog => await _cards.GetBacklogByProjectAsync(scope.ProjectId),
        TaskExportScopeKind.Sprint => await CollectSprintAsync(scope),
        TaskExportScopeKind.Epic => await CollectEpicAsync(scope),
        TaskExportScopeKind.Query => scope.Search is null
            ? []
            : (await _cards.QueryAsync(Unpaged(scope.Search))).Items,
        _ => await _cards.GetByProjectAsync(scope.ProjectId),
    };

    /// <summary>
    /// A sprint's items, and only when the sprint belongs to the project the caller was
    /// authorized against - the id arrives from the client.
    /// </summary>
    private async Task<IReadOnlyList<Card>> CollectSprintAsync(TaskExportScope scope)
    {
        if (scope.SprintId is not long sprintId)
        {
            return [];
        }
        var sprint = await _sprints.GetByIdAsync(sprintId);
        return sprint is null || sprint.ProjectId != scope.ProjectId
            ? []
            : await _cards.GetBySprintAsync(sprintId);
    }

    /// <summary>
    /// A container's work, plus the container itself. Without the container the items' parent
    /// refs would all point outside the file and be dropped on the way in, which turns "export this
    /// epic" into "export a pile of tasks that used to belong to something".
    /// </summary>
    private async Task<IReadOnlyList<Card>> CollectEpicAsync(TaskExportScope scope)
    {
        if (scope.EpicId is not long epicId)
        {
            return [];
        }
        var epic = await _cards.GetByIdAsync(epicId);
        if (epic is null || epic.ProjectId != scope.ProjectId)
        {
            return [];
        }
        var items = await _cards.GetEpicItemsAsync(scope.ProjectId, epicId);
        return new List<Card> { epic }.Concat(items).ToList();
    }

    /// <summary>
    /// The search, as a query for every match rather than one page of them. The cap is
    /// enforced on the result, so an oversized selection is refused with its real size.
    /// </summary>
    private static CardSearch Unpaged(CardSearch search) => new()
    {
        ProjectIds = search.ProjectIds,
        Where = search.Where,
        Sort = search.Sort,
        Offset = 0,
        Limit = TaskTransferLimits.MaxItems + 1, // one over, so "too many" is detectable
    };

    private async Task<Dictionary<long, CardTypeInfo>> ResolveTypesAsync(IReadOnlyList<Card> cards)
    {
        var types = new Dictionary<long, CardTypeInfo>();
        foreach (var typeId in cards.Select(c => c.CardTypeId).Distinct())
        {
            types[typeId] = await _cardTypes.ResolveAsync(typeId);
        }
        return types;
    }

    /// <summary>
    /// Links whose BOTH ends are in the file, as (source card id, link). A link to
    /// something that was not exported cannot be recreated anywhere, so it does not travel.
    /// </summary>
    private async Task<List<(long SourceCardId, ExportLinkDto Link)>> CollectLinksAsync(
        IReadOnlyCollection<long> cardIds, IReadOnlyDictionary<long, string> refById)
    {
        var exported = new List<(long, ExportLinkDto)>();
        var types = (await _linkTypes.GetAllAsync()).ToDictionary(t => t.Id);

        foreach (var link in await _cardLinks.GetForCardsAsync(cardIds))
        {
            if (!refById.ContainsKey(link.SourceCardId) || !refById.TryGetValue(link.TargetCardId, out var to))
            {
                continue;
            }
            exported.Add((link.SourceCardId, new ExportLinkDto
            {
                Type = types.TryGetValue(link.LinkTypeId, out var type) ? type.ForwardLabel : "relates to",
                To = to,
            }));
        }
        return exported;
    }

    /// <summary>
    /// External resources referenced by each card, keyed by card id.
    /// </summary>
    private async Task<Dictionary<long, List<ExportResourceDto>>> CollectResourcesAsync(
        long projectId, IReadOnlyCollection<long> cardIds)
    {
        var uris = cardIds.ToDictionary(CardUri, id => id);
        var byCard = new Dictionary<long, List<ExportResourceDto>>();

        foreach (var pair in await _resources.GetForSubjectsAsync(projectId, uris.Keys.ToList()))
        {
            if (!uris.TryGetValue(pair.Key, out var cardId))
            {
                continue;
            }
            var external = pair.Value
                .Where(r => !r.Uri.StartsWith(InternalUriScheme, StringComparison.OrdinalIgnoreCase))
                .Select(_mapper.Map<ExportResourceDto>)
                .ToList();
            if (external.Count > 0)
            {
                byCard[cardId] = external;
            }
        }
        return byCard;
    }

    private static string CardUri(long cardId) => $"{InternalUriScheme}card/{cardId}";

    /// <summary>
    /// Assignee emails by user id - the one user key that survives a move between
    /// deployments, where an id and even a username may not.
    /// </summary>
    private async Task<Dictionary<Guid, string>> EmailsAsync(IReadOnlyList<Card> cards)
    {
        var ids = cards.Where(c => c.AssignedUserId.HasValue)
            .Select(c => c.AssignedUserId!.Value)
            .Distinct()
            .ToList();
        return ids.Count == 0
            ? []
            : (await _users.GetByIdsAsync(ids)).ToDictionary(u => u.Id, u => u.Email);
    }

    private async Task<Dictionary<long, string>> SprintNamesAsync(long projectId, IReadOnlyList<Card> cards)
    {
        var used = cards.Where(c => c.SprintId.HasValue).Select(c => c.SprintId!.Value).ToHashSet();
        if (used.Count == 0)
        {
            return [];
        }
        return (await _sprints.GetByProjectAsync(projectId))
            .Where(s => used.Contains(s.Id))
            .ToDictionary(s => s.Id, s => s.Name);
    }

    private async Task<List<ExportSprintDto>> SprintDefinitionsAsync(
        long projectId, IEnumerable<string> names)
    {
        var wanted = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (wanted.Count == 0)
        {
            return [];
        }
        return (await _sprints.GetByProjectAsync(projectId))
            .Where(s => wanted.Contains(s.Name))
            .Select(_mapper.Map<ExportSprintDto>)
            .ToList();
    }

    private async Task<List<ExportLinkTypeDto>> LinkTypeDefinitionsAsync(
        IReadOnlyCollection<(long SourceCardId, ExportLinkDto Link)> links)
    {
        var used = links.Select(l => l.Link.Type).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return (await _linkTypes.GetAllAsync())
            .Where(t => used.Contains(t.ForwardLabel))
            .Select(_mapper.Map<ExportLinkTypeDto>)
            .ToList();
    }

    /// <summary>
    /// The states the exported items are actually in, each with the category an importer
    /// falls back to when it has no state of that name.
    /// </summary>
    private static List<ExportWorkflowStateDto> StatesUsedBy(IReadOnlyList<Card> cards) =>
        cards.Select(c => c.State)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(name => new ExportWorkflowStateDto { Name = name, Category = WorkflowCategory.Of(name) })
            .ToList();

    // ---- one item ----

    private TaskExportItemDto BuildItem(
        Card card,
        IReadOnlyDictionary<long, string> refById,
        IReadOnlyDictionary<long, CardTypeInfo> typesById,
        bool minimal,
        TaskExportOptionsDto options,
        IReadOnlyCollection<(long SourceCardId, ExportLinkDto Link)> links,
        IReadOnlyDictionary<long, IReadOnlyList<CardComment>> comments,
        IReadOnlyDictionary<long, IReadOnlyList<CardChecklistItem>> checklists,
        IReadOnlyDictionary<long, List<ExportResourceDto>> resources,
        IReadOnlyDictionary<Guid, string> assignees,
        IReadOnlyDictionary<long, string> sprints)
    {
        var item = _mapper.Map<TaskExportItemDto>(card);
        item.Ref = refById[card.Id];
        item.Type = typesById.TryGetValue(card.CardTypeId, out var type) ? type.Name : "Task";

        // Links are the one inclusion minimal mode may still carry: they are refs into this file
        // and resolve against nothing in the target, so they cost the importer no decisions.
        if (options.Links)
        {
            item.Links = links.Where(l => l.SourceCardId == card.Id).Select(l => l.Link).ToList();
        }

        if (minimal)
        {
            // Type, title and description, and nothing that would ask the importer a question:
            // no state, no sprint, no assignee, no dates, no attribution.
            item.State = null;
            item.Tags = [];
            item.CreatedAt = null;
            item.CreatedByName = null;
            item.StoryPoints = null;
            item.StartDate = null;
            item.DueDate = null;
            return item;
        }

        item.State = card.State;
        if (card.AssignedUserId is Guid userId && assignees.TryGetValue(userId, out var email))
        {
            item.Assignee = email;
        }
        if (card.SprintId is long sprintId && sprints.TryGetValue(sprintId, out var sprintName))
        {
            item.Sprint = sprintName;
        }
        // The parent only when it is IN the file. A ref pointing outside it would be an id in
        // disguise, and would resolve to nothing on the way in. It is written under both names:
        // an older deployment reads a container from "epic" and only a subtask's task from
        // "parent".
        if (card.ParentId is long parentId && refById.TryGetValue(parentId, out var parentRef))
        {
            item.Parent = parentRef;
            item.Epic = parentRef;
        }
        if (options.Comments && comments.TryGetValue(card.Id, out var written))
        {
            item.Comments = written.Select(_mapper.Map<ExportCommentDto>).ToList();
        }
        // The checklist is part of the card, like its description, so full mode always carries it.
        if (checklists.TryGetValue(card.Id, out var checklist))
        {
            item.Checklist = checklist.Select(_mapper.Map<ExportChecklistItemDto>).ToList();
        }
        if (options.Resources && resources.TryGetValue(card.Id, out var referenced))
        {
            item.Resources = referenced;
        }
        if (options.PluginData)
        {
            item.PluginState = ReadPluginState(card.PluginState);
        }
        return item;
    }

    /// <summary>
    /// A card's plugin state as plain string values, namespaced by contributor key exactly as it is
    /// stored. Core does not need to know what any of it means to carry it.
    /// </summary>
    /// <remarks>
    /// Values are flattened to text because that is what a contributed field is - the editor renders
    /// text, selects and dates, and stores strings. Anything else keeps its JSON so nothing is lost;
    /// it simply arrives as the text it was.
    /// </remarks>
    private static Dictionary<string, Dictionary<string, string?>> ReadPluginState(JsonDocument? state)
    {
        var sections = new Dictionary<string, Dictionary<string, string?>>();
        if (state is null || state.RootElement.ValueKind != JsonValueKind.Object)
        {
            return sections;
        }

        foreach (var section in state.RootElement.EnumerateObject())
        {
            if (section.Value.ValueKind != JsonValueKind.Object)
            {
                continue;
            }
            var values = new Dictionary<string, string?>();
            foreach (var field in section.Value.EnumerateObject())
            {
                values[field.Name] = field.Value.ValueKind switch
                {
                    JsonValueKind.Null => null,
                    JsonValueKind.String => field.Value.GetString(),
                    _ => field.Value.GetRawText(),
                };
            }
            if (values.Count > 0)
            {
                sections[section.Name] = values;
            }
        }
        return sections;
    }

    private static bool IsMinimal(string? mode) =>
        string.Equals(mode, "minimal", StringComparison.OrdinalIgnoreCase);
}
