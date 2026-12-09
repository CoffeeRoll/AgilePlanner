using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AgilePlanner.PluginSdk;
using System.Security.Claims;

namespace AgilePlanner.Tests;

/// <summary>
/// Stand-ins for the core services the plugin data surface calls through. They record what they were
/// asked to do, because most of what's worth asserting is exactly that: which service was called,
/// with what, and whether it was called at all.
/// </summary>
internal sealed class FakeCardService : ICardService
{
    private readonly Dictionary<long, CardDto> _cards = [];

    /// <summary>
    /// Set by a test to run inside the card update - the way a lifecycle hook would.
    /// </summary>
    public Func<Task>? DuringUpdate { get; set; }

    public List<string> Calls { get; } = [];
    public UpdateCardDto? LastUpdate { get; private set; }
    public CreateCardDto? LastCreate { get; private set; }
    public long LastCreateId { get; private set; }
    public CardQuery? LastQuery { get; private set; }
    public int QueryTotal { get; set; }

    public CardDto Add(long id, long projectId, Action<CardDto>? customize = null)
    {
        var card = new CardDto
        {
            Id = id,
            ProjectId = projectId,
            Title = $"Card {id}",
            State = "New",
            Type = 0,
        };
        customize?.Invoke(card);
        _cards[id] = card;
        return card;
    }

    public Task<long?> GetProjectIdAsync(long cardId)
        => Task.FromResult(_cards.TryGetValue(cardId, out var c) ? c.ProjectId : (long?)null);

    public Task<CardDto?> GetDtoAsync(long id)
        => Task.FromResult(_cards.TryGetValue(id, out var c) ? Clone(c) : null);

    public async Task<CardDto?> UpdateAsync(long id, UpdateCardDto dto)
    {
        Calls.Add($"update:{id}");
        LastUpdate = dto;
        if (DuringUpdate is not null)
        {
            var during = DuringUpdate;
            DuringUpdate = null; // one shot, or the re-entrancy test never terminates
            await during();
        }
        if (!_cards.TryGetValue(id, out var card))
        {
            return null;
        }
        card.Title = dto.Title;
        card.Description = dto.Description;
        card.StoryPoints = dto.StoryPoints;
        card.DueDate = dto.DueDate;
        card.Tags = dto.Tags ?? [];
        card.State = string.IsNullOrWhiteSpace(dto.State) ? card.State : dto.State;
        card.AssignedUserId = dto.AssignedUserId;
        return Clone(card);
    }

    public Task<CardDto> AddAsync(CreateCardDto cardDto, string createdBy)
    {
        Calls.Add($"create:{cardDto.ProjectId}");
        LastCreate = cardDto;
        var card = Add(_cards.Count + 100, cardDto.ProjectId, c =>
        {
            c.Title = cardDto.Title;
            c.CreatedByName = createdBy;
        });
        LastCreateId = card.Id;
        return Task.FromResult(Clone(card));
    }

    public Task<CardDto?> SetStateAsync(long id, string state)
    {
        Calls.Add($"state:{id}:{state}");
        if (!_cards.TryGetValue(id, out var card))
        {
            return Task.FromResult<CardDto?>(null);
        }
        card.State = state;
        return Task.FromResult<CardDto?>(Clone(card));
    }

    public Task<CardDto?> AssignToUserAsync(long id, Guid? userId)
    {
        Calls.Add($"assign:{id}");
        if (!_cards.TryGetValue(id, out var card))
        {
            return Task.FromResult<CardDto?>(null);
        }
        card.AssignedUserId = userId;
        return Task.FromResult<CardDto?>(Clone(card));
    }

    public Task<CardDto?> AssignToSprintAsync(long id, long? sprintId)
    {
        Calls.Add($"sprint:{id}:{sprintId}");
        if (!_cards.TryGetValue(id, out var card))
        {
            return Task.FromResult<CardDto?>(null);
        }
        card.SprintId = sprintId;
        return Task.FromResult<CardDto?>(Clone(card));
    }

    public Task<bool> DeleteAsync(long id)
    {
        Calls.Add($"delete:{id}");
        return Task.FromResult(_cards.Remove(id));
    }

    public Task<QueryCardsResultDto> QueryAsync(ApiService.Repositories.Search.CardSearch search) =>
        throw new NotSupportedException("The plugin data surface queries through CardQuery.");

    public Task<QueryCardsResultDto> QueryAsync(CardQuery query)
    {
        Calls.Add("query");
        LastQuery = query;
        var items = _cards.Values.Where(c => query.ProjectIds.Contains(c.ProjectId)).Select(Clone).ToList();
        return Task.FromResult(new QueryCardsResultDto { Total = QueryTotal == 0 ? items.Count : QueryTotal, Items = items });
    }

    public Task<IReadOnlyList<CardDto>> GetBySprintAsync(long sprintId)
        => Task.FromResult<IReadOnlyList<CardDto>>([.. _cards.Values.Where(c => c.SprintId == sprintId).Select(Clone)]);

    private static CardDto Clone(CardDto c) => new()
    {
        Id = c.Id,
        ProjectId = c.ProjectId,
        Title = c.Title,
        Description = c.Description,
        Type = c.Type,
        State = c.State,
        Tags = [.. c.Tags],
        StoryPoints = c.StoryPoints,
        Priority = c.Priority,
        Color = c.Color,
        StartDate = c.StartDate,
        DueDate = c.DueDate,
        EpicId = c.EpicId,
        SprintId = c.SprintId,
        AssignedUserId = c.AssignedUserId,
        CreatedByName = c.CreatedByName,
    };

    // Not reached by the plugin data surface.
    public Task<CardDto?> AssignToEpicAsync(long id, long? epicId) => throw new NotSupportedException();
    public Task<CardDto?> AssignToParentAsync(long id, long? parentId) => throw new NotSupportedException();
    public Task<IReadOnlyList<CardDto>> GetAssignedToAsync(Guid userId, IReadOnlyCollection<long> projectIds) => throw new NotSupportedException();
    public Task<IReadOnlyList<CardDto>> GetBacklogAsync(long projectId) => throw new NotSupportedException();
    public Task<IReadOnlyList<CardDto>> GetByBoardAsync(long boardId) => throw new NotSupportedException();
    public Task<IReadOnlyList<CardDto>> GetByProjectAsync(long projectId) => throw new NotSupportedException();
    public Task<EpicsResultDto> GetEpicsAsync(long projectId) => throw new NotSupportedException();
    public Task<IReadOnlyList<CardDto>> GetEpicItemsAsync(long projectId, long? epicId) => throw new NotSupportedException();
    public Task<IReadOnlyList<CardDto>> GetOutsideLevelAsync(long projectId, long levelId) => throw new NotSupportedException();
    public Task<IReadOnlyList<CardDto>> GetArchivedAsync(long projectId, bool deleted) => throw new NotSupportedException();
    public Task<long?> GetDeletedProjectIdAsync(long id) => throw new NotSupportedException();
    public Task<CardDto?> RestoreAsync(long id) => throw new NotSupportedException();
    public Task<(long ProjectId, CardTypeKind Kind)?> GetProjectAndKindAsync(long cardId) => throw new NotSupportedException();
    public Task<CardDto?> GetDtoByRefAsync(string projectKey, int number) => throw new NotSupportedException();
    public Task<CardDto?> MoveAsync(long id, MoveCardDto move) => throw new NotSupportedException();
    public Task<CardDto?> ReorderAsync(long id, ReorderCardDto dto) => throw new NotSupportedException();
    public Task<CardDto?> ScheduleAsync(long id, ScheduleCardDto dto) => throw new NotSupportedException();
    public Task<IReadOnlyList<CardDto>> SearchAsync(long projectId, string term, long? typeId, int limit) => throw new NotSupportedException();
    public Task<IReadOnlyList<CardDto>> SearchAcrossAsync(IReadOnlyCollection<long> projectIds, string term, long? typeId, int limit) => throw new NotSupportedException();
    public Task<CardDto?> SetFlagsAsync(long id, FlagCardDto dto) => throw new NotSupportedException();
}

internal sealed class FakeCommentService(FakeCardService _cards) : ICommentService
{
    public List<CardCommentDto> Posted { get; } = [];

    public Task<CardCommentDto> AddAsync(CreateCommentDto dto, string createdBy)
    {
        var comment = new CardCommentDto
        {
            Id = Posted.Count + 1,
            CardId = dto.CardId,
            Body = dto.Body,
            AuthorName = createdBy,
            CreatedAt = DateTime.UtcNow,
        };
        Posted.Add(comment);
        return Task.FromResult(comment);
    }

    public Task<IReadOnlyList<CardCommentDto>> GetByCardAsync(long cardId)
        => Task.FromResult<IReadOnlyList<CardCommentDto>>([.. Posted.Where(c => c.CardId == cardId)]);

    public async Task<long?> GetCardIdAsync(long commentId)
    {
        var comment = Posted.FirstOrDefault(c => c.Id == commentId);
        return comment is null ? null : await _cards.GetProjectIdAsync(comment.CardId) is null ? null : comment.CardId;
    }

    public Task<bool> DeleteAsync(long id) => throw new NotSupportedException();
}

internal sealed class FakeSprintService : ISprintService
{
    private readonly Dictionary<long, SprintDto> _sprints = [];

    public SprintDto Add(long id, long projectId, bool active = false)
    {
        var sprint = new SprintDto { Id = id, ProjectId = projectId, Name = $"Sprint {id}", IsActive = active };
        _sprints[id] = sprint;
        return sprint;
    }

    public Task<SprintDto?> GetDtoAsync(long id)
        => Task.FromResult(_sprints.TryGetValue(id, out var s) ? s : null);

    public Task<IReadOnlyList<SprintDto>> GetByProjectAsync(long projectId)
        => Task.FromResult<IReadOnlyList<SprintDto>>([.. _sprints.Values.Where(s => s.ProjectId == projectId)]);

    public Task<SprintDto?> GetActiveAsync(long projectId)
        => Task.FromResult(_sprints.Values.FirstOrDefault(s => s.ProjectId == projectId && s.IsActive));

    public Task<SprintDto?> ActivateAsync(long id) => throw new NotSupportedException();
    public Task<SprintDto> AddAsync(CreateSprintDto dto, string createdBy) => throw new NotSupportedException();
    public Task<IReadOnlyList<SprintDto>> AddManyAsync(IReadOnlyList<CreateSprintDto> dtos, string createdBy) => throw new NotSupportedException();
    public Task<SprintDto?> CompleteAsync(long id) => throw new NotSupportedException();
    public Task<bool> DeleteAsync(long id) => throw new NotSupportedException();
    public Task<IReadOnlyList<SprintScopeEventDto>> GetScopeEventsAsync(long sprintId) => throw new NotSupportedException();
    public Task<SprintDto?> UpdateAsync(long id, UpdateSprintDto dto) => throw new NotSupportedException();
}

/// <summary>
/// A membership service that answers from explicit sets - the scenario, not the real logic.
/// </summary>
internal sealed class FakeMemberService : IProjectMemberService
{
    public HashSet<long> CanRead { get; init; } = [];
    public HashSet<long> CanWrite { get; init; } = [];

    public Task<bool> CanAccessAsync(long projectId, ClaimsPrincipal? principal) => Task.FromResult(CanRead.Contains(projectId));
    public Task<bool> CanEditAsync(long projectId, ClaimsPrincipal? principal) => Task.FromResult(CanWrite.Contains(projectId));
    public Task<Guid?> ResolveUserIdAsync(ClaimsPrincipal? principal) => Task.FromResult<Guid?>(Guid.Empty);
    public Task<IReadOnlyList<long>> AccessibleProjectIdsAsync(Guid userId) => Task.FromResult<IReadOnlyList<long>>([.. CanRead]);

    public Task<ProjectMemberDto?> AddAsync(long projectId, AddProjectMemberDto dto) => throw new NotSupportedException();
    public Task<bool> CanAccessAsync(long projectId, Guid userId) => throw new NotSupportedException();
    public Task<bool> CanPlanViaProgramAsync(long projectId, ClaimsPrincipal? principal) => throw new NotSupportedException();
    public Task EnsureCreatorAdminAsync(long projectId, Guid userId) => throw new NotSupportedException();
    public Task<ProjectRole?> GetRoleAsync(long projectId, Guid userId) => throw new NotSupportedException();
    public Task<bool> IsAdminAsync(long projectId, ClaimsPrincipal? principal) => throw new NotSupportedException();
    public Task<IReadOnlyList<ProjectMemberDto>> ListAsync(long projectId) => throw new NotSupportedException();
    public Task<bool> RemoveAsync(long projectId, Guid userId) => throw new NotSupportedException();
    public Task<bool> UpdateRoleAsync(long projectId, Guid userId, int role) => throw new NotSupportedException();
}

/// <summary>
/// Records what reached the unauthorized graph seam - the point of the tests is that
/// nothing does unless the authorizer allowed it first.
/// </summary>
#pragma warning disable CS0618 // Deliberately implementing the obsolete seam under test.
internal sealed class FakeResourceGraph : IResourceGraph
{
    private readonly Dictionary<long, ResourceRefDto> _refs = [];

    public List<string> Calls { get; } = [];
    public string? LastCreatedBy { get; private set; }

    public ResourceRefDto AddRef(long id, string url = "https://ci.example/job/1")
    {
        var reference = new ResourceRefDto { Id = id, Url = url, Title = $"Ref {id}" };
        _refs[id] = reference;
        return reference;
    }

    public Task<ResourceLinkDto?> AttachAsync(
        long projectId, ResourceDescriptor subject, AttachResourceDto input, string createdBy, CancellationToken ct)
    {
        Calls.Add($"attach:{projectId}:{subject.Uri}");
        LastCreatedBy = createdBy;
        return Task.FromResult<ResourceLinkDto?>(new ResourceLinkDto { Id = 1 });
    }

    public Task<ResourceLinkDto?> AttachAsync(
        long projectId, string subjectInput, AttachResourceDto input, string createdBy, CancellationToken ct)
    {
        Calls.Add($"attach:{projectId}:{subjectInput}");
        LastCreatedBy = createdBy;
        return Task.FromResult<ResourceLinkDto?>(new ResourceLinkDto { Id = 1 });
    }

    public Task<ResourceRefDto?> ResolveAsync(long projectId, string input, CancellationToken ct)
    {
        Calls.Add($"resolve:{projectId}:{input}");
        return Task.FromResult<ResourceRefDto?>(new ResourceRefDto { Id = 0, Title = input });
    }

    public Task<IReadOnlyList<ResourceLinkDto>> GetForSubjectAsync(long projectId, string subjectUri, CancellationToken ct)
    {
        Calls.Add($"links:{projectId}:{subjectUri}");
        return Task.FromResult<IReadOnlyList<ResourceLinkDto>>([]);
    }

    public Task<ResourceRefDto?> RefreshAsync(long refId, CancellationToken ct)
    {
        Calls.Add($"refresh:{refId}");
        return Task.FromResult(_refs.GetValueOrDefault(refId));
    }

    public Task<IReadOnlyDictionary<string, ResourceRefDto>> GetRefsByUrlsAsync(
        long projectId, IReadOnlyCollection<string> urls, CancellationToken ct)
    {
        Calls.Add($"refsByUrl:{projectId}");
        return Task.FromResult<IReadOnlyDictionary<string, ResourceRefDto>>(
            _refs.Values.Where(r => r.Url is not null && urls.Contains(r.Url))
                .ToDictionary(r => r.Url!, r => r));
    }
}
#pragma warning restore CS0618

/// <summary>
/// Resource refs by id, for resolving a ref's owning project.
/// </summary>
internal sealed class FakeResourceRepository : IResourceRepository
{
    private readonly Dictionary<long, ResourceRef> _refs = [];

    public void Add(long id, long projectId) => _refs[id] = new ResourceRef { Id = id, ProjectId = projectId };

    public Task<ResourceRef?> GetRefByIdAsync(long id) => Task.FromResult(_refs.GetValueOrDefault(id));

    public Task<ResourceRef?> GetRefByUriAsync(long projectId, string uri) => throw new NotSupportedException();
    public Task<IReadOnlyList<ResourceRef>> GetRefsByIdsAsync(IReadOnlyList<long> ids) => throw new NotSupportedException();
    public Task<ResourceRef> AddRefAsync(ResourceRef reference) => throw new NotSupportedException();
    public Task<ResourceRef> UpdateRefAsync(ResourceRef reference) => throw new NotSupportedException();
    public Task<ResourceLink?> GetLinkByIdAsync(long id) => throw new NotSupportedException();
    public Task<IReadOnlyList<ResourceLink>> GetLinksForRefAsync(long refId) => throw new NotSupportedException();
    public Task<IReadOnlyDictionary<string, ResourceRef>> GetRefsByUrlsAsync(
        long projectId, IReadOnlyCollection<string> urls) => throw new NotSupportedException();
    public Task<IReadOnlyDictionary<string, int>> GetLinkCountsForSubjectsAsync(
        long projectId, IReadOnlyCollection<string> subjectUris) => throw new NotSupportedException();
    public Task<IReadOnlyDictionary<string, IReadOnlyList<ResourceRef>>> GetForSubjectsAsync(
        long projectId, IReadOnlyCollection<string> subjectUris) => throw new NotSupportedException();
    public Task<IReadOnlyList<ResourceRef>> GetRefsByProviderAsync(long projectId, string provider)
        => throw new NotSupportedException();
    public Task<ResourceLink?> FindLinkAsync(long sourceRefId, long targetRefId, string relation) => throw new NotSupportedException();
    public Task<ResourceLink> AddLinkAsync(ResourceLink link) => throw new NotSupportedException();
    public Task<bool> DeleteLinkAsync(long id) => throw new NotSupportedException();
}

internal sealed class FakePluginEnablement(params long[] enabledIn) : IPluginEnablement
{
    private readonly HashSet<long> _enabled = [.. enabledIn];
    public bool IsEnabledForProject(string pluginName, long projectId) => _enabled.Contains(projectId);
}

/// <summary>
/// Grants a fixed capability set everywhere, plus system-actor in named projects.
/// </summary>
internal sealed class FakeGrantStore(IEnumerable<string> capabilities, params long[] systemActorProjects)
    : IPluginGrantStore
{
    private readonly HashSet<string> _capabilities = [.. capabilities];
    private readonly HashSet<long> _systemActor = [.. systemActorProjects];

    public Task<bool> HasCapabilityAsync(string p, long projectId, string capability, CancellationToken ct)
        => Task.FromResult(_capabilities.Contains(capability));

    public Task<bool> IsSystemActorAllowedAsync(string p, long projectId, CancellationToken ct)
        => Task.FromResult(_systemActor.Contains(projectId));
}
