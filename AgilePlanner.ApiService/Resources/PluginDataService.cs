using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Resolves the OWNING project of a record — the authority boundary for every plugin operation
/// (Specs/PluginDataAccess.md §B). Deliberately TOTAL: a record whose owner cannot be resolved is
/// reported as unknown and the caller denies, never default-allows.
/// </summary>
public sealed class OwningProjectResolver(
    ICardService _cards,
    ICommentService _comments,
    ISprintService _sprints,
    IResourceRepository _resources)
{
    /// <summary>The project that owns the work item, or null when it does not exist.</summary>
    public Task<long?> OfWorkItemAsync(long cardId) => _cards.GetProjectIdAsync(cardId);

    /// <summary>The project that owns the graph reference, or null when it does not exist.</summary>
    public async Task<long?> OfResourceRefAsync(long refId)
        => (await _resources.GetRefByIdAsync(refId))?.ProjectId;

    /// <summary>A comment belongs to its work item, which belongs to a project.</summary>
    public async Task<long?> OfCommentAsync(long commentId)
    {
        var cardId = await _comments.GetCardIdAsync(commentId);
        return cardId is null ? null : await _cards.GetProjectIdAsync(cardId.Value);
    }

    /// <summary>The project that owns the sprint, or null when it does not exist.</summary>
    public async Task<long?> OfSprintAsync(long sprintId) => (await _sprints.GetDtoAsync(sprintId))?.ProjectId;
}

/// <summary>
/// What one plugin has spent while serving the current request. Shared by every scope and area the
/// plugin obtains, because the ceilings are per plugin per request — not per accessor, which a
/// runaway loop would simply keep minting.
/// </summary>
public sealed class PluginCallBudget
{
    private int _writes;
    private int _depth;

    /// <summary>Claims one write. Throws rather than truncating: a plugin that silently stops
    /// halfway through leaves the data in a state nobody asked for.</summary>
    public void EnterWrite(string pluginName)
    {
        // A write fires lifecycle hooks; a hook that writes fires more. Nesting past the limit is a
        // cycle, and a cycle is a bug — better a clean, logged error than a project rewritten twice.
        if (_depth >= PluginDataLimits.MaxWriteDepth)
        {
            throw new PluginQuotaExceededException(pluginName, "write nesting depth", PluginDataLimits.MaxWriteDepth);
        }
        if (_writes >= PluginDataLimits.MaxWritesPerRequest)
        {
            throw new PluginQuotaExceededException(pluginName, "writes per request", PluginDataLimits.MaxWritesPerRequest);
        }
        _depth++;
        _writes++;
    }

    public void ExitWrite() => _depth--;
}

/// <summary>The change in flight, as lifecycle hooks and field contributors see it. Reads the same
/// actor the audit trail records, so what a hook sees and what the trail says can't drift.</summary>
public sealed class ChangeOrigin(ApplicationDbContext _db) : IChangeOrigin
{
    public string? PluginName => _db.AuditActor.PluginName;

    public string? UserName =>
        _db.AuditActor.Source == AuditSource.System ? null : _db.AuditActor.UserId;
}

/// <summary>The core services a plugin operation reaches through. Grouped so the areas below don't
/// each carry a nine-argument constructor.</summary>
public sealed class PluginDataDependencies(
    ICardService cards,
    ICommentService comments,
    ISprintService sprints,
    IProjectMemberService members,
    OwningProjectResolver owners,
    PluginAuthorizer authorizer,
#pragma warning disable CS0618 // The unauthorized graph seam: reached only from behind an authorizer.
    IResourceGraph graph,
#pragma warning restore CS0618
    ApplicationDbContext db,
    ILogger<PluginDataService> logger)
{
    public ICardService Cards { get; } = cards;
    public ICommentService Comments { get; } = comments;
    public ISprintService Sprints { get; } = sprints;
    public IProjectMemberService Members { get; } = members;
    public OwningProjectResolver Owners { get; } = owners;
    public PluginAuthorizer Authorizer { get; } = authorizer;

#pragma warning disable CS0618
    public IResourceGraph Graph { get; } = graph;
#pragma warning restore CS0618

    public ApplicationDbContext Db { get; } = db;
    public ILogger Logger { get; } = logger;
}

/// <summary>Mints per-plugin data accessors. Registered once by the host; the SDK's
/// <c>AddPluginData&lt;TPlugin&gt;</c> resolves it and binds the plugin's identity.</summary>
public sealed class PluginDataFactory(PluginDataDependencies _deps) : IPluginDataFactory
{
    public IPluginData For(PluginIdentity identity) => new PluginDataService(identity, _deps);
}

/// <summary>Data access bound to one plugin. Each call must pick an actor, which produces a scope.</summary>
public sealed class PluginDataService(PluginIdentity _identity, PluginDataDependencies _deps) : IPluginData
{
    // One budget per plugin per request, shared by every scope this accessor hands out.
    private readonly PluginCallBudget _budget = new();

    public IPluginDataScope AsUser(ClaimsPrincipal principal)
    {
        // Both facts are recorded: the plugin carried it out, on this person's behalf. Attributing
        // it to only one of them would misrepresent what happened.
        var name = NameOf(principal);
        return new Scope(new PluginCallContext(
            _identity,
            PluginCaller.User(principal),
            AuditActor.PluginForUser(_identity.Name, name),
            name,
            _budget,
            _deps));
    }

    public IPluginDataScope AsPlugin()
        => new Scope(new PluginCallContext(
            _identity,
            PluginCaller.Plugin(),
            AuditActor.PluginAlone(_identity.Name),
            _identity.Name,
            _budget,
            _deps));

    private static string NameOf(ClaimsPrincipal? principal)
        => principal?.Identity?.Name
            ?? principal?.FindFirst("preferred_username")?.Value
            ?? "unknown";

    private sealed class Scope(PluginCallContext context) : IPluginDataScope
    {
        public IGraphData Graph { get; } = new GraphData(context);
        public IWorkItemData WorkItems { get; } = new WorkItemData(context);
        public ICommentData Comments { get; } = new CommentData(context);
        public ISprintData Sprints { get; } = new SprintData(context);
    }
}

/// <summary>
/// One plugin acting as one actor. Every operation in every area goes through
/// <see cref="AuthorizeAsync"/> or <see cref="WriteAsync{T}"/>, so there is one place the checks,
/// the attribution, and the ceilings are applied — and one place to look when asking whether an
/// operation is safe.
/// </summary>
internal sealed class PluginCallContext(
    PluginIdentity identity,
    PluginCaller caller,
    AuditActor actor,
    string authorName,
    PluginCallBudget budget,
    PluginDataDependencies deps)
{
    public PluginIdentity Identity { get; } = identity;
    public PluginCaller Caller { get; } = caller;

    /// <summary>Whose name lands in CreatedByName — the acting user, or the plugin when it acts
    /// alone, so the UI never implies a person did something a robot did.</summary>
    public string AuthorName { get; } = authorName;

    public PluginDataDependencies Deps { get; } = deps;

    public ICardService Cards => Deps.Cards;
    public ICommentService Comments => Deps.Comments;
    public ISprintService Sprints => Deps.Sprints;
    public OwningProjectResolver Owners => Deps.Owners;

#pragma warning disable CS0618 // Superseded for plugins; still the host's own graph contract.
    public IResourceGraph Graph => Deps.Graph;
#pragma warning restore CS0618

    /// <summary>Authorizes against the record's owning project, or throws.</summary>
    public Task AuthorizeAsync(string capability, long projectId, bool isWrite, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Deps.Authorizer.EnsureAsync(Identity, Caller, capability, projectId, isWrite, ct);
    }

    /// <summary>The same question, answered rather than thrown — for narrowing a search scope.</summary>
    public Task<bool> MayAsync(string capability, long projectId, CancellationToken ct)
        => Deps.Authorizer.IsAllowedAsync(Identity, Caller, capability, projectId, isWrite: false, ct);

    /// <summary>
    /// Runs an authorized write with attribution and the ceilings applied. The audit actor is set
    /// for the duration and handed back after: the same DbContext serves the rest of the request,
    /// and it must not keep blaming the plugin.
    /// </summary>
    public async Task<T> WriteAsync<T>(Func<Task<T>> operation)
    {
        try
        {
            budget.EnterWrite(Identity.Name);
        }
        catch (PluginQuotaExceededException ex)
        {
            // Worth surfacing for the same reason a denial is: a plugin hitting a ceiling is either
            // looping or doing far more than anyone expected of it.
            Deps.Logger.LogWarning(
                "Plugin '{Plugin}' hit the {Limit} limit of {Value}", ex.Plugin, ex.Limit, ex.Value);
            throw;
        }

        var previous = Deps.Db.AuditActor;
        Deps.Db.AuditActor = actor;
        try
        {
            return await operation();
        }
        finally
        {
            Deps.Db.AuditActor = previous;
            budget.ExitWrite();
        }
    }

    /// <summary>The projects this actor may search. <c>AsUser</c> gets the user's own; a plugin
    /// acting alone gets nothing implicitly — it must name where it is working.</summary>
    public async Task<IReadOnlyList<long>> SearchableProjectsAsync(CancellationToken ct)
    {
        if (Caller.Kind != PluginActorKind.User)
        {
            // There is no "everywhere" for a plugin with no user: system-actor mode is granted per
            // project, so an unscoped search would be asking the host to guess.
            throw new PluginAccessDeniedException(Identity.Name, PluginCapabilities.WorkItemsRead, 0,
                "a query made without a user must name the projects to search");
        }

        var userId = await Deps.Members.ResolveUserIdAsync(Caller.Principal);
        return userId is null ? [] : await Deps.Members.AccessibleProjectIdsAsync(userId.Value);
    }
}

/// <summary>
/// Work-item reads and writes. Every method resolves the item's owning project first: visibility of
/// a record from a program, a public project, or a graph link never confers authority over it.
/// </summary>
/// <remarks>
/// Writes go through <see cref="ICardService"/>, never the repository — that is what keeps workflow
/// validity, card-type rules, sprint scope events, program planning rules, ref-number sequencing and
/// the lifecycle-hook fan-out intact (Specs/PluginDataAccess.md §E).
/// </remarks>
internal sealed class WorkItemData(PluginCallContext _ctx) : IWorkItemData
{
    public async Task<CardDto?> GetAsync(long cardId, CancellationToken ct)
    {
        var projectId = await _ctx.Owners.OfWorkItemAsync(cardId);
        if (projectId is null)
        {
            return null; // doesn't exist — a different answer from "not allowed"
        }
        await _ctx.AuthorizeAsync(PluginCapabilities.WorkItemsRead, projectId.Value, isWrite: false, ct);
        return await _ctx.Cards.GetDtoAsync(cardId);
    }

    public async Task<WorkItemPage> QueryAsync(WorkItemQuery query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var projectIds = await ResolveScopeAsync(query, ct);
        if (projectIds.Count == 0)
        {
            return new WorkItemPage { Total = 0, Items = [] };
        }

        var result = await _ctx.Cards.QueryAsync(new CardQuery
        {
            ProjectIds = projectIds,
            Term = query.Term,
            TypeId = query.TypeId,
            State = query.State,
            AssignedUserId = query.AssignedUserId,
            Tag = query.Tag,
            Sort = query.Sort,
            Descending = query.Descending,
            Offset = Math.Max(0, query.Skip),
            // Capped rather than refused: a plugin asking for everything gets a page and a total
            // telling it there is more, which is the shape that makes callers page properly.
            Limit = Math.Clamp(query.Take, 1, PluginDataLimits.MaxPageSize),
        });

        return new WorkItemPage { Total = result.Total, Items = result.Items };
    }

    /// <summary>
    /// Which projects the search actually runs over. Naming projects narrows and is checked
    /// strictly; naming none searches everything the caller can already see, silently excluding
    /// what it can't — a search is scoped, not refused.
    /// </summary>
    private async Task<IReadOnlyList<long>> ResolveScopeAsync(WorkItemQuery query, CancellationToken ct)
    {
        if (query.ProjectIds is { Count: > 0 })
        {
            foreach (var projectId in query.ProjectIds.Distinct())
            {
                await _ctx.AuthorizeAsync(PluginCapabilities.WorkItemsRead, projectId, isWrite: false, ct);
            }
            return [.. query.ProjectIds.Distinct()];
        }

        var candidates = await _ctx.SearchableProjectsAsync(ct);
        var permitted = new List<long>(candidates.Count);
        foreach (var projectId in candidates)
        {
            if (await _ctx.MayAsync(PluginCapabilities.WorkItemsRead, projectId, ct))
            {
                permitted.Add(projectId);
            }
        }
        return permitted;
    }

    public async Task<CardDto> CreateAsync(CreateWorkItem command, CancellationToken ct)
    {
        await _ctx.AuthorizeAsync(PluginCapabilities.WorkItemsWrite, command.ProjectId, isWrite: true, ct);

        return await _ctx.WriteAsync(() => _ctx.Cards.AddAsync(new CreateCardDto
        {
            ProjectId = command.ProjectId,
            Title = command.Title,
            Type = command.TypeId,
            Description = command.Description,
            StoryPoints = command.StoryPoints,
            Priority = command.Priority,
            Tags = command.Tags?.ToList(),
            EpicId = command.EpicId,
            SprintId = command.SprintId,
            StartDate = command.StartDate,
            DueDate = command.DueDate,
        }, _ctx.AuthorName));
    }

    public async Task<CardDto?> UpdateAsync(long cardId, UpdateWorkItem command, CancellationToken ct)
    {
        var projectId = await _ctx.Owners.OfWorkItemAsync(cardId);
        if (projectId is null)
        {
            return null;
        }
        await _ctx.AuthorizeAsync(PluginCapabilities.WorkItemsWrite, projectId.Value, isWrite: true, ct);

        var current = await _ctx.Cards.GetDtoAsync(cardId);
        if (current is null)
        {
            return null;
        }
        if (command.IsEmpty)
        {
            return current; // nothing was set; don't spend a write or an audit row saying so
        }

        return await _ctx.WriteAsync(() => _ctx.Cards.UpdateAsync(cardId, Merge(current, command)));
    }

    public async Task<IReadOnlyList<CardDto>> UpdateManyAsync(
        IReadOnlyList<long> cardIds, UpdateWorkItem command, CancellationToken ct)
    {
        if (cardIds.Count > PluginDataLimits.MaxBatchSize)
        {
            throw new PluginQuotaExceededException(
                _ctx.Identity.Name, "batch size", PluginDataLimits.MaxBatchSize);
        }

        // Authorize the whole batch before touching anything: a batch that fails halfway leaves the
        // caller with no way to know what landed.
        var targets = new List<long>();
        foreach (var cardId in cardIds.Distinct())
        {
            var projectId = await _ctx.Owners.OfWorkItemAsync(cardId);
            if (projectId is null)
            {
                continue; // not found is not a refusal
            }
            await _ctx.AuthorizeAsync(PluginCapabilities.WorkItemsWrite, projectId.Value, isWrite: true, ct);
            targets.Add(cardId);
        }

        var updated = new List<CardDto>(targets.Count);
        foreach (var cardId in targets)
        {
            var current = await _ctx.Cards.GetDtoAsync(cardId);
            if (current is null)
            {
                continue;
            }
            if (command.IsEmpty)
            {
                updated.Add(current);
                continue;
            }
            var result = await _ctx.WriteAsync(() => _ctx.Cards.UpdateAsync(cardId, Merge(current, command)));
            if (result is not null)
            {
                updated.Add(result);
            }
        }
        return updated;
    }

    public async Task<bool> SetStoryPointsAsync(long cardId, int points, CancellationToken ct)
        => await UpdateAsync(cardId, new UpdateWorkItem { StoryPoints = Math.Max(0, points) }, ct) is not null;

    public async Task<bool> TransitionAsync(long cardId, string state, CancellationToken ct)
    {
        var projectId = await _ctx.Owners.OfWorkItemAsync(cardId);
        if (projectId is null)
        {
            return false;
        }
        await _ctx.AuthorizeAsync(PluginCapabilities.WorkItemsTransition, projectId.Value, isWrite: true, ct);

        // SetStateAsync validates the state against the project's workflow and returns null when it
        // isn't reachable — an invalid state is a bad request, not a denial.
        return await _ctx.WriteAsync(() => _ctx.Cards.SetStateAsync(cardId, state)) is not null;
    }

    public async Task<bool> AssignAsync(long cardId, Guid? userId, CancellationToken ct)
    {
        var projectId = await _ctx.Owners.OfWorkItemAsync(cardId);
        if (projectId is null)
        {
            return false;
        }
        await _ctx.AuthorizeAsync(PluginCapabilities.WorkItemsAssign, projectId.Value, isWrite: true, ct);
        return await _ctx.WriteAsync(() => _ctx.Cards.AssignToUserAsync(cardId, userId)) is not null;
    }

    public async Task<bool> DeleteAsync(long cardId, CancellationToken ct)
    {
        var projectId = await _ctx.Owners.OfWorkItemAsync(cardId);
        if (projectId is null)
        {
            return false;
        }
        await _ctx.AuthorizeAsync(PluginCapabilities.WorkItemsDelete, projectId.Value, isWrite: true, ct);
        return await _ctx.WriteAsync(() => _ctx.Cards.DeleteAsync(cardId));
    }

    /// <summary>
    /// Folds the patch onto the card's current values. <see cref="ICardService.UpdateAsync"/> takes a
    /// whole DTO and replaces what it's given, so anything the plugin didn't set has to be carried
    /// across explicitly — this method is the only thing standing between "set the estimate" and
    /// "blank the description".
    /// </summary>
    private static UpdateCardDto Merge(CardDto current, UpdateWorkItem command) => new()
    {
        // Patched fields.
        Title = command.Title.Or(current.Title),
        Description = command.Description.Or(current.Description),
        StoryPoints = command.StoryPoints.Or(current.StoryPoints),
        Priority = command.Priority.Or(current.Priority),
        Color = command.Color.Or(current.Color),
        Tags = command.Tags.IsSet
            ? command.Tags.Or(null)?.ToList() ?? []
            : current.Tags,
        StartDate = command.StartDate.Or(current.StartDate),
        DueDate = command.DueDate.Or(current.DueDate),
        EpicId = command.EpicId.Or(current.EpicId),

        // Carried across untouched. State and AssignedUserId are here rather than in the patch by
        // design: they need their own capabilities, so this path must never move them.
        BoardId = current.BoardId,
        ColumnId = current.ColumnId,
        SwimlaneId = current.SwimlaneId,
        SprintId = current.SprintId,
        ProgramEpicId = current.ProgramEpicId,
        Type = current.Type,
        State = current.State,
        SortOrder = current.SortOrder,
        AllocatedMinutes = current.AllocatedMinutes,
        SpentMinutes = current.SpentMinutes,
        AssignedUserId = current.AssignedUserId,
        CreatedByName = current.CreatedByName,
    };
}

/// <summary>Comments on work items; the owning project is the work item's.</summary>
internal sealed class CommentData(PluginCallContext _ctx) : ICommentData
{
    public async Task<IReadOnlyList<CardCommentDto>?> GetForWorkItemAsync(long cardId, CancellationToken ct)
    {
        var projectId = await _ctx.Owners.OfWorkItemAsync(cardId);
        if (projectId is null)
        {
            return null;
        }
        // Reading an item's comments is reading the item — no separate read capability to grant.
        await _ctx.AuthorizeAsync(PluginCapabilities.WorkItemsRead, projectId.Value, isWrite: false, ct);
        return await _ctx.Comments.GetByCardAsync(cardId);
    }

    public async Task<CardCommentDto?> AddAsync(long cardId, string body, CancellationToken ct)
    {
        var projectId = await _ctx.Owners.OfWorkItemAsync(cardId);
        if (projectId is null)
        {
            return null;
        }
        await _ctx.AuthorizeAsync(PluginCapabilities.CommentsWrite, projectId.Value, isWrite: true, ct);

        return await _ctx.WriteAsync(() => _ctx.Comments.AddAsync(
            new CreateCommentDto { CardId = cardId, Body = body }, _ctx.AuthorName));
    }
}

/// <summary>Sprint reads, and moving work items between sprints.</summary>
internal sealed class SprintData(PluginCallContext _ctx) : ISprintData
{
    public async Task<IReadOnlyList<SprintDto>> GetByProjectAsync(long projectId, CancellationToken ct)
    {
        await _ctx.AuthorizeAsync(PluginCapabilities.SprintsRead, projectId, isWrite: false, ct);
        return await _ctx.Sprints.GetByProjectAsync(projectId);
    }

    public async Task<SprintDto?> GetActiveAsync(long projectId, CancellationToken ct)
    {
        await _ctx.AuthorizeAsync(PluginCapabilities.SprintsRead, projectId, isWrite: false, ct);
        return await _ctx.Sprints.GetActiveAsync(projectId);
    }

    public async Task<IReadOnlyList<CardDto>?> GetWorkItemsAsync(long sprintId, CancellationToken ct)
    {
        var projectId = await _ctx.Owners.OfSprintAsync(sprintId);
        if (projectId is null)
        {
            return null;
        }
        // Both, because it is both: listing a sprint and reading its items.
        await _ctx.AuthorizeAsync(PluginCapabilities.SprintsRead, projectId.Value, isWrite: false, ct);
        await _ctx.AuthorizeAsync(PluginCapabilities.WorkItemsRead, projectId.Value, isWrite: false, ct);
        return await _ctx.Cards.GetBySprintAsync(sprintId);
    }

    public async Task<bool> SetWorkItemSprintAsync(long cardId, long? sprintId, CancellationToken ct)
    {
        var projectId = await _ctx.Owners.OfWorkItemAsync(cardId);
        if (projectId is null)
        {
            return false;
        }
        await _ctx.AuthorizeAsync(PluginCapabilities.SprintsWrite, projectId.Value, isWrite: true, ct);

        // A sprint from another project would move the item across a boundary the caller was never
        // authorized for — check the sprint's owner, not just the item's.
        if (sprintId is not null)
        {
            var sprintProjectId = await _ctx.Owners.OfSprintAsync(sprintId.Value);
            if (sprintProjectId != projectId)
            {
                return false;
            }
        }

        return await _ctx.WriteAsync(() => _ctx.Cards.AssignToSprintAsync(cardId, sprintId)) is not null;
    }
}

/// <summary>
/// The reference graph, authorized per call. The underlying <see cref="IResourceGraph"/> attaches
/// links with no permission check at all — it was written to trust the calling plugin's controller.
/// This is the seam that stops trusting it.
/// </summary>
internal sealed class GraphData(PluginCallContext _ctx) : IGraphData
{
    public async Task<ResourceRefDto?> ResolveAsync(long projectId, string input, CancellationToken ct)
    {
        await _ctx.AuthorizeAsync(PluginCapabilities.GraphRead, projectId, isWrite: false, ct);
        return await _ctx.Graph.ResolveAsync(projectId, input, ct);
    }

    public async Task<IReadOnlyList<ResourceLinkDto>> GetForSubjectAsync(
        long projectId, string subjectUri, CancellationToken ct)
    {
        await _ctx.AuthorizeAsync(PluginCapabilities.GraphRead, projectId, isWrite: false, ct);
        return await _ctx.Graph.GetForSubjectAsync(projectId, subjectUri, ct);
    }

    public async Task<ResourceRefDto?> RefreshAsync(long refId, CancellationToken ct)
    {
        // A ref id carries no project, so resolve the owner before deciding anything — the same rule
        // as everywhere else: authority follows the record, not the caller's context.
        var projectId = await _ctx.Owners.OfResourceRefAsync(refId);
        if (projectId is null)
        {
            return null;
        }
        await _ctx.AuthorizeAsync(PluginCapabilities.GraphRead, projectId.Value, isWrite: false, ct);
        return await _ctx.Graph.RefreshAsync(refId, ct);
    }

    public async Task<IReadOnlyDictionary<string, ResourceRefDto>> GetRefsByUrlsAsync(
        long projectId, IReadOnlyCollection<string> urls, CancellationToken ct)
    {
        await _ctx.AuthorizeAsync(PluginCapabilities.GraphRead, projectId, isWrite: false, ct);
        return await _ctx.Graph.GetRefsByUrlsAsync(projectId, urls, ct);
    }

    public async Task<ResourceLinkDto?> AttachAsync(
        long projectId, ResourceDescriptor subject, AttachResourceDto input, CancellationToken ct)
    {
        await _ctx.AuthorizeAsync(PluginCapabilities.GraphWrite, projectId, isWrite: true, ct);
        return await _ctx.WriteAsync(() => _ctx.Graph.AttachAsync(projectId, subject, input, _ctx.AuthorName, ct));
    }

    public async Task<ResourceLinkDto?> AttachAsync(
        long projectId, string subjectInput, AttachResourceDto input, CancellationToken ct)
    {
        await _ctx.AuthorizeAsync(PluginCapabilities.GraphWrite, projectId, isWrite: true, ct);
        return await _ctx.WriteAsync(() => _ctx.Graph.AttachAsync(projectId, subjectInput, input, _ctx.AuthorName, ct));
    }
}
