namespace AgilePlanner.PluginSdk;

/// <summary>
/// Normalized result of resolving user input: everything the reference graph needs
/// to create or update a resource node.
/// </summary>
public sealed class ResourceDescriptor
{
    public required string Provider { get; init; }
    public required string Kind { get; init; }

    /// <summary>
    /// Canonical identity URI - the per-project dedupe key.
    /// </summary>
    public required string Uri { get; init; }

    public required string Title { get; init; }
    public string? Url { get; init; }
    public string? ExternalId { get; init; }
    public string? Status { get; init; }
    public string? MetadataJson { get; init; }

    /// <summary>
    /// True when live provider data backs this descriptor (sets LastSyncedAt);
    /// false when it was built from input parsing alone.
    /// </summary>
    public bool Synced { get; init; }
}

/// <summary>
/// A read-only snapshot of a stored resource node, handed to providers for
/// refresh/content calls (plugins never see the host's persistence types).
/// </summary>
public sealed class ResourceRefSnapshot
{
    public required string Provider { get; init; }
    public required string Kind { get; init; }
    public required string Uri { get; init; }
    public required string Title { get; init; }
    public string? Url { get; init; }
    public string? ExternalId { get; init; }
    public string? Status { get; init; }
    public string? MetadataJson { get; init; }
}
