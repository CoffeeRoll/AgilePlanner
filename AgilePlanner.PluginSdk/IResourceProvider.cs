using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// The plugin seam of the reference graph. A provider owns one class of resources: it
/// recognizes raw user input, resolves it into a normalized <see cref="ResourceDescriptor"/>,
/// and optionally refreshes cached metadata, searches, or serves content. Register
/// implementations from your plugin's <see cref="IAgilePlannerPlugin.ConfigureServices"/> -
/// the registry, API, and UI pick them up automatically. See PLUGINS.md in the AgilePlanner
/// repository (this type ships as a package, so that file is not beside your plugin).
/// </summary>
public interface IResourceProvider
{
    /// <summary>
    /// Stable unique key, stored on every ref this provider resolves (e.g. "mytool").
    /// </summary>
    string Key { get; }

    string DisplayName { get; }

    /// <summary>
    /// Resolution order: lower runs first. Catch-all providers use a high value.
    /// </summary>
    int Priority { get; }

    /// <summary>
    /// Resource kinds this provider can produce, for provider-agnostic UIs.
    /// </summary>
    IReadOnlyList<string> Kinds { get; }

    /// <summary>
    /// Human hint describing what input this provider understands.
    /// </summary>
    string InputHint { get; }

    /// <summary>
    /// Cheap syntactic check - no I/O. The registry only calls
    /// <see cref="ResolveAsync"/> on providers that claim the input.
    /// </summary>
    bool CanResolve(string input);

    /// <summary>
    /// Resolves input to a descriptor, or null when it turns out not to be resolvable after
    /// all (the registry then tries the next claiming provider). Providers should degrade
    /// gracefully: if their backing service is unreachable, return a descriptor built from
    /// the input alone rather than failing.
    /// </summary>
    Task<ResourceDescriptor?> ResolveAsync(string input, long projectId, CancellationToken ct);

    /// <summary>
    /// Re-reads live metadata for an existing ref (title/status/metadata), or null
    /// when nothing could be fetched (caller keeps the cached values).
    /// </summary>
    Task<ResourceDescriptor?> RefreshAsync(ResourceRefSnapshot current, CancellationToken ct);

    /// <summary>
    /// Browser-facing base URL of the provider's backing service, when it has one.
    /// UIs use it for provider-specific actions.
    /// </summary>
    string? PublicBaseUrl => null;

    /// <summary>
    /// Gives the provider a chance to load configuration before its SYNCHRONOUS members are used.
    ///
    /// <para>
    /// Settings are read from the database per request (<c>IPluginSettings</c>), which is async,
    /// while <see cref="PublicBaseUrl"/> and <see cref="CanResolve"/> are not - and cannot become
    /// async without changing every provider. The host awaits this first, so a provider backed by
    /// settings has its values by the time those members are called.
    /// </para>
    ///
    /// <para>
    /// A default no-op, so providers configured the old way (bound <c>IOptions</c>) are unaffected
    /// and no existing plugin has to change. A provider that skips it degrades to its deployment
    /// configuration rather than to nothing.
    /// </para>
    /// </summary>
    Task PrepareAsync(CancellationToken ct) => Task.CompletedTask;

    /// <summary>
    /// Typeahead search over this provider's resources so users can confirm a reference is
    /// real before attaching it. Each hit carries a ready-to-attach input string (a URL or a
    /// ref like "REQ-7") that this provider is guaranteed to resolve. Providers without a
    /// meaningful search return no hits (the default).
    /// </summary>
    Task<IReadOnlyList<ResourceSearchHit>> SearchAsync(string query, long projectId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<ResourceSearchHit>>([]);

    /// <summary>
    /// Fetches the resource's live BODY (not just metadata) for in-app rendering - e.g. the
    /// a documentation provider returns a page's markdown so in-app views can render the
    /// page inline. Null when the provider has no content concept or it is unavailable (the
    /// default).
    /// </summary>
    Task<ResourceContent?> GetContentAsync(ResourceRefSnapshot current, CancellationToken ct)
        => Task.FromResult<ResourceContent?>(null);
}

/// <summary>
/// A provider search hit: the descriptor to preview plus the exact input string
/// that, when attached, resolves back to this resource.
/// </summary>
public sealed class ResourceSearchHit
{
    public required string Input { get; init; }
    public required ResourceDescriptor Descriptor { get; init; }
}

/// <summary>
/// A resource's renderable body, as served by its provider.
/// </summary>
public sealed class ResourceContent
{
    /// <summary>
    /// Body format; currently always "markdown".
    /// </summary>
    public required string Format { get; init; }

    public required string Body { get; init; }
    public string? Title { get; init; }
    public System.DateTime? UpdatedAt { get; init; }
}
