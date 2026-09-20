using System;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// The common asset node of the reference graph: a project-scoped handle to *anything
/// addressable* - an internal card, an external tool's resource, a plain URL, or any
/// resource a plugin provider understands. Nodes are deduplicated per project by canonical
/// <see cref="Uri"/>, and <see cref="ResourceLink"/> edges connect them, so "task AGP-12
/// references PR mytool://team/app/pull/7" and future relations all live in one graph.
/// </summary>
public class ResourceRef
{
    public long Id { get; set; }

    /// <summary>
    /// Owning project. The same external resource referenced from two projects is two
    /// nodes - this keeps permissions and caching strictly project-scoped.
    /// </summary>
    public long ProjectId { get; set; }

    /// <summary>
    /// Key of the provider plugin that resolved (and can refresh) this resource,
    /// e.g. "card", "link", or a plugin's provider key.
    /// </summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary>
    /// Provider-defined resource kind, e.g. "card", "pull-request", "issue",
    /// "commit", "repository", "page", "link".
    /// </summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>
    /// Canonical identity, e.g. "agileplanner://card/42",
    /// "mytool://team/app/pull/7". Unique per project.
    /// </summary>
    public string Uri { get; set; } = string.Empty;

    /// <summary>
    /// Browser-openable URL, when the resource lives outside the app.
    /// </summary>
    public string? Url { get; set; }

    /// <summary>
    /// Provider-native identifier ("team/app#7", a card id, a wiki path).
    /// </summary>
    public string? ExternalId { get; set; }

    /// <summary>
    /// Cached display title; refreshed by the provider on demand.
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Cached provider status ("open", "merged", "closed", "missing", ...).
    /// </summary>
    public string? Status { get; set; }

    /// <summary>
    /// Provider-specific JSON payload for richer plugin UIs; opaque to the core.
    /// </summary>
    public string? MetadataJson { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string CreatedByName { get; set; } = string.Empty;

    /// <summary>
    /// When cached fields were last confirmed against the provider; null = never.
    /// </summary>
    public DateTime? LastSyncedAt { get; set; }
}
