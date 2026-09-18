using AgilePlanner.Dtos.Planner;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// Host-implemented, subject-agnostic access to the reference graph, so a feature plugin's entities
/// can be first-class graph nodes without the host knowing the entity type. The subject is always
/// identified by its canonical URI (e.g. <c>agileplanner://myfeature/{id}</c>) or a full
/// <see cref="ResourceDescriptor"/> - never by a per-entity core method.
/// </summary>
/// <remarks>
/// Superseded for plugins by <see cref="IGraphData"/> (via <see cref="IPluginData{TPlugin}"/>). The
/// difference is not ergonomics: this interface performs NO permission check of its own - it was
/// written to trust the calling plugin's controller to have done it. That is exactly the assumption
/// Specs/PluginDataAccess.md exists to remove.
/// </remarks>
[Obsolete("Superseded by IPluginData<TPlugin>: data.AsUser(User).Graph. This interface attaches " +
    "links with no permission check, trusting the caller; the data API requires graph:read/graph:write " +
    "and checks the acting user against the owning project. See Specs/PluginDataAccess.md.")]
public interface IResourceGraph
{
    /// <summary>
    /// Ensures the subject's own node exists (upserted from <paramref name="subject"/>),
    /// resolves <paramref name="input"/> through the provider registry, and links the two.
    /// Idempotent; null when nothing could resolve the input.
    /// </summary>
    Task<ResourceLinkDto?> AttachAsync(
        long projectId, ResourceDescriptor subject, AttachResourceDto input, string createdBy, CancellationToken ct);

    /// <summary>
    /// Same as <see cref="AttachAsync(long, ResourceDescriptor, AttachResourceDto, string, CancellationToken)"/>,
    /// but the SUBJECT is itself resolved from raw input (a ref like "REQ-7", a URL, ...) through the
    /// provider registry - so a plugin can link subjects owned elsewhere without describing them.
    /// Null when either side fails to resolve.
    /// </summary>
    Task<ResourceLinkDto?> AttachAsync(
        long projectId, string subjectInput, AttachResourceDto input, string createdBy, CancellationToken ct);

    /// <summary>
    /// Resolves raw input (a ref, a URL, ...) to a preview through the provider registry
    /// without persisting anything. Null when no provider claims it.
    /// </summary>
    Task<ResourceRefDto?> ResolveAsync(long projectId, string input, CancellationToken ct);

    /// <summary>
    /// Every edge touching the subject node, both directions. Empty when the subject has
    /// never referenced (or been referenced by) anything.
    /// </summary>
    Task<IReadOnlyList<ResourceLinkDto>> GetForSubjectAsync(long projectId, string subjectUri, CancellationToken ct);

    /// <summary>
    /// Re-reads live metadata for a stored ref through its provider (e.g. a Jenkins job's
    /// current build status). Null when the ref doesn't exist.
    /// </summary>
    Task<ResourceRefDto?> RefreshAsync(long refId, CancellationToken ct);

    /// <summary>
    /// The refs whose browser <c>Url</c> is one of <paramref name="urls"/>, keyed by url -
    /// a batched lookup for list enrichment (e.g. each row's linked external resource by stored url).
    /// </summary>
    Task<IReadOnlyDictionary<string, ResourceRefDto>> GetRefsByUrlsAsync(
        long projectId, IReadOnlyCollection<string> urls, CancellationToken ct);
}
