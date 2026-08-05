using AgilePlanner.Dtos.Planner;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// Host-implemented, subject-agnostic access to the reference graph, so a feature plugin's entities
/// can be first-class graph nodes without the host knowing the entity type. The subject is always
/// identified by its canonical URI (e.g. <c>agileplanner://pipeline/{id}</c>) or a full
/// <see cref="ResourceDescriptor"/> — never by a per-entity core method.
/// </summary>
public interface IResourceGraph
{
    /// <summary>Ensures the subject's own node exists (upserted from <paramref name="subject"/>),
    /// resolves <paramref name="input"/> through the provider registry, and links the two.
    /// Idempotent; null when nothing could resolve the input.</summary>
    Task<ResourceLinkDto?> AttachAsync(
        long projectId, ResourceDescriptor subject, AttachResourceDto input, string createdBy, CancellationToken ct);

    /// <summary>Every edge touching the subject node, both directions. Empty when the subject has
    /// never referenced (or been referenced by) anything.</summary>
    Task<IReadOnlyList<ResourceLinkDto>> GetForSubjectAsync(long projectId, string subjectUri, CancellationToken ct);

    /// <summary>Re-reads live metadata for a stored ref through its provider (e.g. a Jenkins job's
    /// current build status). Null when the ref doesn't exist.</summary>
    Task<ResourceRefDto?> RefreshAsync(long refId, CancellationToken ct);

    /// <summary>The refs whose browser <c>Url</c> is one of <paramref name="urls"/>, keyed by url —
    /// a batched lookup for list enrichment (e.g. each pipeline's own CI job by stored JobUrl).</summary>
    Task<IReadOnlyDictionary<string, ResourceRefDto>> GetRefsByUrlsAsync(
        long projectId, IReadOnlyCollection<string> urls, CancellationToken ct);
}
