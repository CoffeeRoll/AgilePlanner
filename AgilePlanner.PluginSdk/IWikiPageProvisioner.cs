using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.PluginSdk;

/// <summary>A wiki page's canonical + edit URLs, as returned by page provisioning.</summary>
public sealed record WikiPageLink(string Url, string EditUrl);

/// <summary>
/// Optional plugin capability: provision documentation pages in an external wiki. The host's
/// requirements editor uses the first registered implementation for its "Edit on Wiki.js"
/// flow; when no plugin provides one, the feature simply stays hidden.
/// </summary>
public interface IWikiPageProvisioner
{
    /// <summary>
    /// Ensures a wiki page exists at <paramref name="path"/>, seeding it with the given
    /// markdown when newly created — existing pages are never overwritten. Returns the
    /// page's view/edit URLs, or null when the wiki is not configured or unreachable.
    /// </summary>
    Task<WikiPageLink?> EnsurePageAsync(string path, string title, string markdown, CancellationToken ct);
}
