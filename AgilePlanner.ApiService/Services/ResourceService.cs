using AgilePlanner.PluginSdk;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Resources.Providers;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// The reference graph: cards (and, later, other entities) reference any resource a provider
/// plugin can resolve — internal cards, Gitea PRs/issues/commits, Wiki.js pages, plain URLs.
/// Nodes are upserted per (project, canonical URI); edges are labeled and idempotent.
/// Also implements the SDK's <see cref="IResourceGraph"/>, the subject-agnostic surface feature
/// plugins use to join the graph without any per-entity core code.
/// </summary>
public class ResourceService(
    IResourceRepository _resources,
    ICardRepository _cards,
    IProjectRepository _projects,
    IRequirementRepository _requirements,
    ITestPlanRepository _testPlans,
    ResourceProviderRegistry _registry,
    IEnumerable<IWikiPageProvisioner> _wikiProvisioners,
    PluginGate _pluginGate,
    ILogger<ResourceService> _logger) : IResourceService, IResourceGraph
{
    public async Task<long?> GetProjectIdForCardAsync(long cardId)
        => (await _cards.GetByIdAsync(cardId))?.ProjectId;

    public async Task<long?> GetProjectIdForRequirementAsync(long requirementId)
        => (await _requirements.GetByIdAsync(requirementId))?.ProjectId;

    public async Task<long?> GetProjectIdForTestPlanAsync(long testPlanId)
        => (await _testPlans.GetByIdAsync(testPlanId))?.ProjectId;

    public async Task<long?> GetProjectIdForLinkAsync(long linkId)
    {
        var link = await _resources.GetLinkByIdAsync(linkId);
        if (link is null)
        {
            return null;
        }
        return (await _resources.GetRefByIdAsync(link.SourceRefId))?.ProjectId;
    }

    public async Task<long?> GetProjectIdForRefAsync(long refId)
        => (await _resources.GetRefByIdAsync(refId))?.ProjectId;

    public async Task<IReadOnlyList<ResourceLinkDto>> GetForCardAsync(long cardId, CancellationToken ct)
    {
        var card = await _cards.GetByIdAsync(cardId);
        return card is null ? [] : await GetForSubjectAsync(card.ProjectId, CardUri(cardId));
    }

    public async Task<IReadOnlyList<ResourceLinkDto>> GetForRequirementAsync(long requirementId, CancellationToken ct)
    {
        var requirement = await _requirements.GetByIdAsync(requirementId);
        return requirement is null ? [] : await GetForSubjectAsync(requirement.ProjectId, RequirementUri(requirementId));
    }

    public async Task<ResourceLinkDto?> AttachToCardAsync(
        long cardId, AttachResourceDto dto, string createdBy, CancellationToken ct)
    {
        var card = await _cards.GetByIdAsync(cardId);
        if (card is null)
        {
            return null;
        }
        var sourceRef = await EnsureCardRefAsync(card, createdBy, ct);
        return await AttachAsync(card.ProjectId, sourceRef, dto, createdBy, ct);
    }

    public async Task<ResourceLinkDto?> AttachToRequirementAsync(
        long requirementId, AttachResourceDto dto, string createdBy, CancellationToken ct)
    {
        var requirement = await _requirements.GetByIdAsync(requirementId);
        if (requirement is null)
        {
            return null;
        }
        var sourceRef = await UpsertRefAsync(
            requirement.ProjectId, RequirementResourceProvider.Describe(requirement), createdBy);
        return await AttachAsync(requirement.ProjectId, sourceRef, dto, createdBy, ct);
    }

    public async Task<IReadOnlyList<ResourceLinkDto>> GetForTestPlanAsync(long testPlanId, CancellationToken ct)
    {
        var plan = await _testPlans.GetByIdAsync(testPlanId);
        return plan is null ? [] : await GetForSubjectAsync(plan.ProjectId, $"agileplanner://testplan/{testPlanId}");
    }

    public async Task<ResourceLinkDto?> AttachToTestPlanAsync(
        long testPlanId, AttachResourceDto dto, string createdBy, CancellationToken ct)
    {
        var plan = await _testPlans.GetByIdAsync(testPlanId);
        if (plan is null)
        {
            return null;
        }
        var sourceRef = await UpsertRefAsync(
            plan.ProjectId, Resources.Providers.TestPlanResourceProvider.Describe(plan), createdBy);
        return await AttachAsync(plan.ProjectId, sourceRef, dto, createdBy, ct);
    }

    // ---- IResourceGraph (the SDK's subject-agnostic surface for feature plugins) ----

    async Task<ResourceLinkDto?> IResourceGraph.AttachAsync(
        long projectId, ResourceDescriptor subject, AttachResourceDto input, string createdBy, CancellationToken ct)
    {
        var sourceRef = await UpsertRefAsync(projectId, subject, createdBy);
        return await AttachAsync(projectId, sourceRef, input, createdBy, ct);
    }

    Task<IReadOnlyList<ResourceLinkDto>> IResourceGraph.GetForSubjectAsync(
        long projectId, string subjectUri, CancellationToken ct)
        => GetForSubjectAsync(projectId, subjectUri);

    async Task<IReadOnlyDictionary<string, ResourceRefDto>> IResourceGraph.GetRefsByUrlsAsync(
        long projectId, IReadOnlyCollection<string> urls, CancellationToken ct)
    {
        var refs = await _resources.GetRefsByUrlsAsync(projectId, urls);
        return refs.ToDictionary(kv => kv.Key, kv => ToDto(kv.Value));
    }

    /// <summary>Shared edge listing for any subject node (card, requirement, future types).</summary>
    private async Task<IReadOnlyList<ResourceLinkDto>> GetForSubjectAsync(long projectId, string subjectUri)
    {
        var subjectRef = await _resources.GetRefByUriAsync(projectId, subjectUri);
        if (subjectRef is null)
        {
            return []; // never referenced anything — no node yet
        }

        var links = await _resources.GetLinksForRefAsync(subjectRef.Id);
        if (links.Count == 0)
        {
            return [];
        }

        var otherIds = links
            .Select(l => l.SourceRefId == subjectRef.Id ? l.TargetRefId : l.SourceRefId)
            .Distinct()
            .ToList();
        var others = (await _resources.GetRefsByIdsAsync(otherIds)).ToDictionary(r => r.Id);

        var result = new List<ResourceLinkDto>();
        foreach (var link in links)
        {
            var outgoing = link.SourceRefId == subjectRef.Id;
            if (!others.TryGetValue(outgoing ? link.TargetRefId : link.SourceRefId, out var other))
            {
                continue;
            }
            result.Add(new ResourceLinkDto
            {
                Id = link.Id,
                Relation = link.Relation,
                Direction = outgoing ? "outgoing" : "incoming",
                Resource = ToDto(other),
            });
        }
        return result;
    }

    /// <summary>Shared attach: resolve input, upsert the target node, create the edge.</summary>
    private async Task<ResourceLinkDto?> AttachAsync(
        long projectId, ResourceRef sourceRef, AttachResourceDto dto, string createdBy, CancellationToken ct)
    {
        var descriptor = await _registry.ResolveAsync(dto.Input, projectId, ct);
        if (descriptor is null)
        {
            return null;
        }

        var targetRef = await UpsertRefAsync(projectId, descriptor, createdBy);
        if (sourceRef.Id == targetRef.Id)
        {
            return null; // a node referencing itself is meaningless
        }

        var relation = string.IsNullOrWhiteSpace(dto.Relation) ? "references" : dto.Relation.Trim();

        // Idempotent: re-attaching the same resource with the same relation returns the edge.
        var link = await _resources.FindLinkAsync(sourceRef.Id, targetRef.Id, relation)
            ?? await _resources.AddLinkAsync(new ResourceLink
            {
                SourceRefId = sourceRef.Id,
                TargetRefId = targetRef.Id,
                Relation = relation,
                CreatedAt = DateTime.UtcNow,
                CreatedByName = createdBy,
            });

        _logger.LogInformation(
            "{SourceUri} {Relation} {Uri} (provider {Provider})",
            sourceRef.Uri, relation, targetRef.Uri, targetRef.Provider);

        return new ResourceLinkDto
        {
            Id = link.Id,
            Relation = link.Relation,
            Direction = "outgoing",
            Resource = ToDto(targetRef),
        };
    }

    public Task<bool> DetachAsync(long linkId) => _resources.DeleteLinkAsync(linkId);

    public async Task<ResourceRefDto?> ResolveAsync(long projectId, string input, CancellationToken ct)
    {
        var descriptor = await _registry.ResolveAsync(input, projectId, ct);
        return descriptor is null ? null : ToDto(descriptor, projectId);
    }

    public async Task<ResourceRefDto?> RefreshAsync(long refId, CancellationToken ct)
    {
        var reference = await _resources.GetRefByIdAsync(refId);
        if (reference is null)
        {
            return null;
        }

        var provider = _registry.Find(reference.Provider);
        var descriptor = provider is null ? null : await provider.RefreshAsync(ToSnapshot(reference), ct);
        if (descriptor is not null)
        {
            ApplyDescriptor(reference, descriptor);
            reference = await _resources.UpdateRefAsync(reference);
        }
        return ToDto(reference);
    }

    public async Task<ResourceContentDto?> GetContentAsync(long refId, CancellationToken ct)
    {
        var reference = await _resources.GetRefByIdAsync(refId);
        if (reference is null)
        {
            return null;
        }
        var provider = _registry.Find(reference.Provider);
        var content = provider is null ? null : await provider.GetContentAsync(ToSnapshot(reference), ct);
        return content is null
            ? null
            : new ResourceContentDto
            {
                Format = content.Format,
                Body = content.Body,
                Title = content.Title,
                UpdatedAt = content.UpdatedAt,
            };
    }

    public async Task<WikiPageLinkDto?> PublishRequirementToWikiAsync(
        long requirementId, string createdBy, CancellationToken ct)
    {
        var requirement = await _requirements.GetByIdAsync(requirementId);
        if (requirement is null)
        {
            return null;
        }

        // Pages live under a per-project root node so each project's requirements tree stays
        // organized in the wiki: {project-key}/requirements/req-{n}.
        var project = await _projects.GetByIdAsync(requirement.ProjectId);
        var projectRoot = (project?.Key is { Length: > 0 } key ? key : $"project-{requirement.ProjectId}")
            .ToLowerInvariant();
        var path = $"{projectRoot}/requirements/req-{requirement.Number}";

        // Provided by whichever plugin registers a wiki page provisioner (the Wiki.js plugin,
        // out of the box); without one — or with the plugin disabled system-wide or for this
        // project — the feature reports "not configured".
        var provisioner = _wikiProvisioners.FirstOrDefault(p => _pluginGate.IsEnabledForProject(p, requirement.ProjectId));
        if (provisioner is null)
        {
            return null;
        }
        var page = await provisioner.EnsurePageAsync(
            path, $"REQ-{requirement.Number} {requirement.Title}", requirement.Body, ct);
        if (page is null)
        {
            return null;
        }

        // Keep the graph linked; idempotent on repeat clicks.
        await AttachToRequirementAsync(requirementId,
            new AttachResourceDto { Input = page.Url, Relation = "is documented by" }, createdBy, ct);

        return new WikiPageLinkDto { Url = page.Url, EditUrl = page.EditUrl };
    }

    public IReadOnlyList<ResourceProviderDto> GetProviders(long? projectId = null) =>
        (projectId is long pid ? _registry.ForProject(pid) : _registry.All)
        .Select(p => new ResourceProviderDto
        {
            Key = p.Key,
            DisplayName = p.DisplayName,
            Kinds = p.Kinds.ToList(),
            InputHint = p.InputHint,
            PublicBaseUrl = p.PublicBaseUrl,
        }).ToList();

    public async Task<IReadOnlyList<ResourceSearchResultDto>> SearchAsync(
        long projectId, string query, CancellationToken ct)
    {
        var hits = await _registry.SearchAsync(query, projectId, limit: 12, ct);
        return hits.Select(h => new ResourceSearchResultDto
        {
            Input = h.Input,
            Resource = ToDto(h.Descriptor, projectId),
        }).ToList();
    }

    // ---- internals ----

    /// <summary>Plugins get a read-only snapshot, never the persistence entity.</summary>
    private static ResourceRefSnapshot ToSnapshot(ResourceRef r) => new()
    {
        Provider = r.Provider,
        Kind = r.Kind,
        Uri = r.Uri,
        Title = r.Title,
        Url = r.Url,
        ExternalId = r.ExternalId,
        Status = r.Status,
        MetadataJson = r.MetadataJson,
    };

    private static string CardUri(long cardId) => $"agileplanner://card/{cardId}";

    private static string RequirementUri(long requirementId) => $"agileplanner://requirement/{requirementId}";

    /// <summary>Cards join the graph lazily: their node is created the first time they
    /// reference (or are referenced by) something.</summary>
    private async Task<ResourceRef> EnsureCardRefAsync(Card card, string createdBy, CancellationToken ct)
    {
        var existing = await _resources.GetRefByUriAsync(card.ProjectId, CardUri(card.Id));
        if (existing is not null)
        {
            return existing;
        }

        var project = await _projects.GetByIdAsync(card.ProjectId);
        var descriptor = new ResourceDescriptor
        {
            Provider = "card",
            Kind = "card",
            Uri = CardUri(card.Id),
            Title = $"{project?.Key}-{card.Number} · {card.Title}",
            ExternalId = card.Id.ToString(),
            Status = card.State,
            Synced = true,
        };
        return await UpsertRefAsync(card.ProjectId, descriptor, createdBy);
    }

    private async Task<ResourceRef> UpsertRefAsync(long projectId, ResourceDescriptor descriptor, string createdBy)
    {
        var existing = await _resources.GetRefByUriAsync(projectId, descriptor.Uri);
        if (existing is not null)
        {
            ApplyDescriptor(existing, descriptor);
            return await _resources.UpdateRefAsync(existing);
        }

        var reference = new ResourceRef
        {
            ProjectId = projectId,
            Provider = descriptor.Provider,
            Kind = descriptor.Kind,
            Uri = descriptor.Uri,
            CreatedAt = DateTime.UtcNow,
            CreatedByName = createdBy,
        };
        ApplyDescriptor(reference, descriptor);
        return await _resources.AddRefAsync(reference);
    }

    private static void ApplyDescriptor(ResourceRef reference, ResourceDescriptor descriptor)
    {
        reference.Kind = descriptor.Kind;
        reference.Title = descriptor.Title;
        reference.Url = descriptor.Url ?? reference.Url;
        reference.ExternalId = descriptor.ExternalId ?? reference.ExternalId;
        reference.Status = descriptor.Status ?? reference.Status;
        reference.MetadataJson = descriptor.MetadataJson ?? reference.MetadataJson;
        reference.UpdatedAt = DateTime.UtcNow;
        if (descriptor.Synced)
        {
            reference.LastSyncedAt = DateTime.UtcNow;
        }
    }

    private static ResourceRefDto ToDto(ResourceRef r) => new()
    {
        Id = r.Id,
        ProjectId = r.ProjectId,
        Provider = r.Provider,
        Kind = r.Kind,
        Uri = r.Uri,
        Url = r.Url,
        ExternalId = r.ExternalId,
        Title = r.Title,
        Status = r.Status,
        MetadataJson = r.MetadataJson,
        LastSyncedAt = r.LastSyncedAt,
    };

    /// <summary>Preview DTO for an unpersisted descriptor (resolve endpoint).</summary>
    private static ResourceRefDto ToDto(ResourceDescriptor d, long projectId) => new()
    {
        Id = 0,
        ProjectId = projectId,
        Provider = d.Provider,
        Kind = d.Kind,
        Uri = d.Uri,
        Url = d.Url,
        ExternalId = d.ExternalId,
        Title = d.Title,
        Status = d.Status,
        MetadataJson = d.MetadataJson,
        LastSyncedAt = d.Synced ? DateTime.UtcNow : null,
    };
}
