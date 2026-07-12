using AgilePlanner.PluginSdk;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources.Providers;

/// <summary>
/// Resolves test runs by their "RUN-4" ref (same project), so work items can reference the
/// run that verified them. Like REQ/TST, the RUN prefix is effectively reserved.
/// </summary>
public partial class TestRunResourceProvider(ITestRunRepository _runs) : IResourceProvider
{
    public const string ProviderKey = "testrun";

    [GeneratedRegex(@"^[Rr][Uu][Nn]-(\d{1,9})$")]
    private static partial Regex RefPattern();

    public string Key => ProviderKey;
    public string DisplayName => "Test run";
    public int Priority => 15;
    public IReadOnlyList<string> Kinds => ["testrun"];
    public string InputHint => "A test run ref like RUN-4 (same project)";

    public bool CanResolve(string input) => RefPattern().IsMatch(input);

    public async Task<ResourceDescriptor?> ResolveAsync(string input, long projectId, CancellationToken ct)
    {
        var match = RefPattern().Match(input);
        if (!match.Success)
        {
            return null;
        }
        var run = await _runs.GetByNumberAsync(projectId, int.Parse(match.Groups[1].Value));
        return run is null ? null : Describe(run);
    }

    public async Task<ResourceDescriptor?> RefreshAsync(ResourceRefSnapshot current, CancellationToken ct)
    {
        if (!long.TryParse(current.ExternalId, out var id))
        {
            return null;
        }
        var run = await _runs.GetByIdAsync(id);
        if (run is null)
        {
            return new ResourceDescriptor
            {
                Provider = ProviderKey,
                Kind = "testrun",
                Uri = current.Uri,
                Title = current.Title,
                ExternalId = current.ExternalId,
                Status = "missing",
                Synced = true,
            };
        }
        return Describe(run);
    }

    public async Task<IReadOnlyList<ResourceSearchHit>> SearchAsync(string query, long projectId, CancellationToken ct)
    {
        var term = query.Trim();
        var all = await _runs.GetByProjectAsync(projectId);
        return all
            .Where(r => $"RUN-{r.Number}".Contains(term, System.StringComparison.OrdinalIgnoreCase))
            .Take(5)
            .Select(r => new ResourceSearchHit { Input = $"RUN-{r.Number}", Descriptor = Describe(r) })
            .ToList();
    }

    internal static ResourceDescriptor Describe(TestRun run) => new()
    {
        Provider = ProviderKey,
        Kind = "testrun",
        Uri = $"agileplanner://testrun/{run.Id}",
        Title = $"RUN-{run.Number} · test run ({run.CreatedAt:yyyy-MM-dd})",
        ExternalId = run.Id.ToString(),
        Status = run.Status,
        Synced = true,
    };
}
