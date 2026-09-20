using AgilePlanner.Dtos.Planner;
using AgilePlanner.PluginSdk;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.PluginSdk.Testing;

/// <summary>
/// An in-memory <see cref="IPluginData"/> that enforces capability grants the way the host does.
/// </summary>
/// <remarks>
/// A plugin author had no way to test against the data API without running a whole instance
/// (Specs/CodeQualityReview.md B5).
/// <para>
/// <b>Enforcing the grants is the point.</b> A fake that simply returned data would let somebody
/// write a plugin, watch every test pass, ship it, and discover in an administrator's deployment
/// that the manifest never declared <c>workitems:write</c>. The failure would arrive as a
/// <see cref="PluginAccessDeniedException"/> from inside a request, in a deployment the author
/// cannot see. So this throws exactly where the host throws.
/// </para>
/// <para>
/// It also keeps the host's two return conventions, which are easy to get backwards and expensive
/// to get backwards: <b>not found</b> is null or false, <b>not allowed</b> throws. A refusal that
/// can be ignored is a refusal that silently corrupts.
/// </para>
/// <example>
/// <code>
/// var data = new FakePluginData(PluginCapabilities.WorkItemsRead);
/// data.Seed(new CardDto { Id = 1, ProjectId = 7, Title = "Fix the thing" });
///
/// var card = await data.AsPlugin().WorkItems.GetAsync(1, CancellationToken.None);
///
/// // ...and writing without the grant throws, as it would in a real deployment:
/// await Assert.ThrowsAsync&lt;PluginAccessDeniedException&gt;(
///     () => data.AsPlugin().WorkItems.DeleteAsync(1, CancellationToken.None));
/// </code>
/// </example>
/// </remarks>
public sealed class FakePluginData : IPluginData
{
    private readonly HashSet<string> _granted;
    private readonly Dictionary<long, CardDto> _cards = [];
    private readonly Dictionary<long, List<CardCommentDto>> _comments = [];
    private readonly Dictionary<long, SprintDto> _sprints = [];
    private long _nextId = 1;

    /// <param name="granted">
    /// The capabilities an administrator has granted. Pass the same list the plugin's manifest
    /// declares - that is what makes an under-declared manifest fail here rather than in
    /// production.
    /// </param>
    public FakePluginData(params string[] granted) =>
        _granted = new HashSet<string>(granted, StringComparer.Ordinal);

    /// <summary>The name used in refusal messages, so they read like the host's.</summary>
    public string PluginName { get; set; } = "plugin-under-test";

    /// <summary>Every call made through this fake, for asserting on what a plugin actually did.</summary>
    public List<string> Calls { get; } = [];

    /// <summary>Whether <c>AsPlugin()</c> is permitted, mirroring a project's system-actor opt-in.</summary>
    public bool SystemActorAllowed { get; set; } = true;

    /// <summary>Adds a work item the plugin can find. Assigns an id when the DTO has none.</summary>
    public CardDto Seed(CardDto card)
    {
        if (card.Id == 0)
        {
            card.Id = _nextId++;
        }
        _nextId = Math.Max(_nextId, card.Id + 1);
        _cards[card.Id] = card;
        return card;
    }

    /// <summary>Adds a sprint the plugin can find.</summary>
    public SprintDto Seed(SprintDto sprint)
    {
        if (sprint.Id == 0)
        {
            sprint.Id = _nextId++;
        }
        _sprints[sprint.Id] = sprint;
        return sprint;
    }

    public IPluginDataScope AsUser(ClaimsPrincipal principal) => new Scope(this, actingAsPlugin: false);

    public IPluginDataScope AsPlugin()
    {
        if (!SystemActorAllowed)
        {
            throw new PluginAccessDeniedException(
                PluginName, capability: "system-actor", projectId: 0,
                "This project has not opted in to system-actor mode, so AsPlugin() is refused. "
                    + "Set SystemActorAllowed to model a project that has.");
        }
        return new Scope(this, actingAsPlugin: true);
    }

    private void Require(string capability, string operation)
    {
        Calls.Add(operation);
        if (!_granted.Contains(capability))
        {
            throw new PluginAccessDeniedException(
                PluginName, capability, projectId: 0,
                $"{operation} requires the '{capability}' capability, which this plugin was not "
                    + "granted. Declare it in the plugin's capability manifest, or do not call this.");
        }
    }

    private sealed class Scope(FakePluginData owner, bool actingAsPlugin) : IPluginDataScope
    {
        public IWorkItemData WorkItems { get; } = new WorkItems(owner);
        public ICommentData Comments { get; } = new Comments(owner);
        public ISprintData Sprints { get; } = new Sprints(owner);
        public IGraphData Graph { get; } = new Graph(owner);

        /// <summary>Exposed so a test can assert which identity a code path used.</summary>
        public bool ActingAsPlugin { get; } = actingAsPlugin;
    }

    private sealed class WorkItems(FakePluginData o) : IWorkItemData
    {
        public Task<CardDto?> GetAsync(long cardId, CancellationToken ct)
        {
            o.Require(PluginCapabilities.WorkItemsRead, nameof(GetAsync));
            return Task.FromResult(o._cards.TryGetValue(cardId, out var c) ? c : null);
        }

        public Task<WorkItemPage> QueryAsync(WorkItemQuery query, CancellationToken ct)
        {
            o.Require(PluginCapabilities.WorkItemsRead, nameof(QueryAsync));
            var items = o._cards.Values
                .Where(c => query.ProjectIds is null || query.ProjectIds.Contains(c.ProjectId))
                .Where(c => query.Term is null
                    || c.Title.Contains(query.Term, StringComparison.OrdinalIgnoreCase))
                .ToList();
            return Task.FromResult(new WorkItemPage { Items = items, Total = items.Count });
        }

        public Task<CardDto> CreateAsync(CreateWorkItem command, CancellationToken ct)
        {
            o.Require(PluginCapabilities.WorkItemsWrite, nameof(CreateAsync));
            return Task.FromResult(o.Seed(new CardDto
            {
                ProjectId = command.ProjectId,
                Title = command.Title,
            }));
        }

        public Task<CardDto?> UpdateAsync(long cardId, UpdateWorkItem command, CancellationToken ct)
        {
            o.Require(PluginCapabilities.WorkItemsWrite, nameof(UpdateAsync));
            if (!o._cards.TryGetValue(cardId, out var card))
            {
                return Task.FromResult<CardDto?>(null);
            }
            // Patch<T>.Or is what makes partial updates correct: a field the caller never
            // mentioned keeps its current value, which is NOT the same as one explicitly set to
            // null. Getting this backwards is how a plugin that meant to change a title silently
            // blanks a description.
            card.Title = command.Title.Or(card.Title);
            card.Description = command.Description.Or(card.Description) ?? "";
            card.StoryPoints = command.StoryPoints.Or(card.StoryPoints);
            return Task.FromResult<CardDto?>(card);
        }

        public Task<IReadOnlyList<CardDto>> UpdateManyAsync(
            IReadOnlyList<long> cardIds, UpdateWorkItem command, CancellationToken ct)
        {
            o.Require(PluginCapabilities.WorkItemsWrite, nameof(UpdateManyAsync));
            var updated = cardIds
                .Where(o._cards.ContainsKey)
                .Select(id => o._cards[id])
                .ToList();
            return Task.FromResult<IReadOnlyList<CardDto>>(updated);
        }

        public Task<bool> SetStoryPointsAsync(long cardId, int points, CancellationToken ct)
        {
            o.Require(PluginCapabilities.WorkItemsWrite, nameof(SetStoryPointsAsync));
            if (!o._cards.TryGetValue(cardId, out var card))
            {
                return Task.FromResult(false);
            }
            card.StoryPoints = points;
            return Task.FromResult(true);
        }

        public Task<bool> TransitionAsync(long cardId, string state, CancellationToken ct)
        {
            o.Require(PluginCapabilities.WorkItemsTransition, nameof(TransitionAsync));
            if (!o._cards.TryGetValue(cardId, out var card))
            {
                return Task.FromResult(false);
            }
            card.State = state;
            return Task.FromResult(true);
        }

        public Task<bool> AssignAsync(long cardId, Guid? userId, CancellationToken ct)
        {
            o.Require(PluginCapabilities.WorkItemsAssign, nameof(AssignAsync));
            if (!o._cards.TryGetValue(cardId, out var card))
            {
                return Task.FromResult(false);
            }
            card.AssignedUserId = userId;
            return Task.FromResult(true);
        }

        public Task<bool> DeleteAsync(long cardId, CancellationToken ct)
        {
            o.Require(PluginCapabilities.WorkItemsDelete, nameof(DeleteAsync));
            return Task.FromResult(o._cards.Remove(cardId));
        }
    }

    private sealed class Comments(FakePluginData o) : ICommentData
    {
        public Task<IReadOnlyList<CardCommentDto>?> GetForWorkItemAsync(long cardId, CancellationToken ct)
        {
            o.Require(PluginCapabilities.WorkItemsRead, nameof(GetForWorkItemAsync));
            if (!o._cards.ContainsKey(cardId))
            {
                return Task.FromResult<IReadOnlyList<CardCommentDto>?>(null);
            }
            var list = o._comments.TryGetValue(cardId, out var c) ? c : [];
            return Task.FromResult<IReadOnlyList<CardCommentDto>?>(list);
        }

        public Task<CardCommentDto?> AddAsync(long cardId, string body, CancellationToken ct)
        {
            o.Require(PluginCapabilities.CommentsWrite, nameof(AddAsync));
            if (!o._cards.ContainsKey(cardId))
            {
                return Task.FromResult<CardCommentDto?>(null);
            }
            var comment = new CardCommentDto { Id = o._nextId++, CardId = cardId, Body = body };
            if (!o._comments.TryGetValue(cardId, out var list))
            {
                o._comments[cardId] = list = [];
            }
            list.Add(comment);
            return Task.FromResult<CardCommentDto?>(comment);
        }
    }

    private sealed class Sprints(FakePluginData o) : ISprintData
    {
        public Task<IReadOnlyList<SprintDto>> GetByProjectAsync(long projectId, CancellationToken ct)
        {
            o.Require(PluginCapabilities.SprintsRead, nameof(GetByProjectAsync));
            return Task.FromResult<IReadOnlyList<SprintDto>>(
                o._sprints.Values.Where(s => s.ProjectId == projectId).ToList());
        }

        public Task<SprintDto?> GetActiveAsync(long projectId, CancellationToken ct)
        {
            o.Require(PluginCapabilities.SprintsRead, nameof(GetActiveAsync));
            return Task.FromResult(
                o._sprints.Values.FirstOrDefault(s => s.ProjectId == projectId && s.IsActive));
        }

        public Task<IReadOnlyList<CardDto>?> GetWorkItemsAsync(long sprintId, CancellationToken ct)
        {
            o.Require(PluginCapabilities.SprintsRead, nameof(GetWorkItemsAsync));
            if (!o._sprints.ContainsKey(sprintId))
            {
                return Task.FromResult<IReadOnlyList<CardDto>?>(null);
            }
            return Task.FromResult<IReadOnlyList<CardDto>?>(
                o._cards.Values.Where(c => c.SprintId == sprintId).ToList());
        }

        public Task<bool> SetWorkItemSprintAsync(long cardId, long? sprintId, CancellationToken ct)
        {
            o.Require(PluginCapabilities.WorkItemsWrite, nameof(SetWorkItemSprintAsync));
            if (!o._cards.TryGetValue(cardId, out var card))
            {
                return Task.FromResult(false);
            }
            card.SprintId = sprintId;
            return Task.FromResult(true);
        }
    }

    /// <summary>
    /// The reference graph. Deliberately minimal: it answers "nothing found" rather than
    /// pretending to resolve, so a plugin's own not-found handling is what gets exercised.
    /// </summary>
    private sealed class Graph(FakePluginData o) : IGraphData
    {
        public Task<ResourceRefDto?> ResolveAsync(long projectId, string input, CancellationToken ct)
        {
            o.Require(PluginCapabilities.GraphRead, nameof(ResolveAsync));
            return Task.FromResult<ResourceRefDto?>(null);
        }

        public Task<IReadOnlyList<ResourceLinkDto>> GetForSubjectAsync(
            long projectId, string subjectUri, CancellationToken ct)
        {
            o.Require(PluginCapabilities.GraphRead, nameof(GetForSubjectAsync));
            return Task.FromResult<IReadOnlyList<ResourceLinkDto>>([]);
        }

        public Task<ResourceRefDto?> RefreshAsync(long refId, CancellationToken ct)
        {
            o.Require(PluginCapabilities.GraphRead, nameof(RefreshAsync));
            return Task.FromResult<ResourceRefDto?>(null);
        }

        public Task<IReadOnlyDictionary<string, ResourceRefDto>> GetRefsByUrlsAsync(
            long projectId, IReadOnlyCollection<string> urls, CancellationToken ct)
        {
            o.Require(PluginCapabilities.GraphRead, nameof(GetRefsByUrlsAsync));
            return Task.FromResult<IReadOnlyDictionary<string, ResourceRefDto>>(
                new Dictionary<string, ResourceRefDto>());
        }

        public Task<ResourceLinkDto?> AttachAsync(
            long projectId, ResourceDescriptor subject, AttachResourceDto input, CancellationToken ct)
        {
            o.Require(PluginCapabilities.GraphWrite, nameof(AttachAsync));
            return Task.FromResult<ResourceLinkDto?>(null);
        }

        public Task<ResourceLinkDto?> AttachAsync(
            long projectId, string subjectInput, AttachResourceDto input, CancellationToken ct)
        {
            o.Require(PluginCapabilities.GraphWrite, nameof(AttachAsync));
            return Task.FromResult<ResourceLinkDto?>(null);
        }
    }
}
