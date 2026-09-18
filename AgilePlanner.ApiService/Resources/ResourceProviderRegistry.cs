using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Fans user input out to the registered <see cref="IResourceProvider"/> plugins, in priority
/// order. First provider that claims and successfully resolves the input wins.
/// </summary>
public class ResourceProviderRegistry(
    IEnumerable<IResourceProvider> providers,
    PluginGate gate,
    ILogger<ResourceProviderRegistry> logger)
{
    // Providers from plugins a system admin disabled are filtered out per request, so
    // toggling takes effect immediately without a restart.
    private readonly IReadOnlyList<IResourceProvider> _ordered =
        providers.Where(gate.IsEnabled).OrderBy(p => p.Priority).ToList();

    public IReadOnlyList<IResourceProvider> All => _ordered;

    /// <summary>
    /// Providers available to one project - the system set minus plugins the
    /// project's admins turned off in project settings.
    /// </summary>
    public IReadOnlyList<IResourceProvider> ForProject(long projectId) =>
        _ordered.Where(p => gate.IsEnabledForProject(p, projectId)).ToList();

    public IResourceProvider? Find(string key) =>
        _ordered.FirstOrDefault(p => p.Key == key);

    public IResourceProvider? Find(string key, long projectId) =>
        _ordered.FirstOrDefault(p => p.Key == key && gate.IsEnabledForProject(p, projectId));

    public async Task<ResourceDescriptor?> ResolveAsync(string input, long projectId, CancellationToken ct)
    {
        var trimmed = input.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        foreach (var provider in ForProject(projectId))
        {
            // Settings-backed providers load their configuration here, because CanResolve is
            // synchronous and settings are read from the database. See IResourceProvider.PrepareAsync.
            await provider.PrepareAsync(ct);
            if (!provider.CanResolve(trimmed))
            {
                continue;
            }
            var descriptor = await provider.ResolveAsync(trimmed, projectId, ct);
            if (descriptor is not null)
            {
                return descriptor;
            }
        }
        return null;
    }

    /// <summary>
    /// Typeahead search across every provider plugin, in priority order. A failing
    /// provider is skipped - search must never break because one backing service is down.
    /// </summary>
    public async Task<IReadOnlyList<ResourceSearchHit>> SearchAsync(
        string query, long projectId, int limit, CancellationToken ct)
    {
        var results = new List<ResourceSearchHit>();
        foreach (var provider in ForProject(projectId))
        {
            if (results.Count >= limit)
            {
                break;
            }
            try
            {
                results.AddRange(await provider.SearchAsync(query, projectId, ct));
            }
            catch (System.Exception ex)
            {
                logger.LogInformation("Search failed in provider {Provider}: {Message}", provider.Key, ex.Message);
            }
        }
        return results.Take(limit).ToList();
    }
}
