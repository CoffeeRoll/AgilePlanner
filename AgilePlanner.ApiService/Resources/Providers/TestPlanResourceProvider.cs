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
/// Resolves test plan documents by their "TST-3" ref (same project). Like the requirement
/// provider, the TST prefix is effectively reserved — a project whose key is literally "TST"
/// would shadow test plans, an accepted tradeoff.
/// </summary>
public partial class TestPlanResourceProvider(ITestPlanRepository _testPlans) : IResourceProvider
{
    public const string ProviderKey = "testplan";

    [GeneratedRegex(@"^[Tt][Ss][Tt]-(\d{1,9})$")]
    private static partial Regex RefPattern();

    public string Key => ProviderKey;
    public string DisplayName => "Test plan";
    public int Priority => 14;
    public IReadOnlyList<string> Kinds => ["testplan"];
    public string InputHint => "A test plan ref like TST-3 (same project)";

    public bool CanResolve(string input) => RefPattern().IsMatch(input);

    public async Task<ResourceDescriptor?> ResolveAsync(string input, long projectId, CancellationToken ct)
    {
        var match = RefPattern().Match(input);
        if (!match.Success)
        {
            return null;
        }
        var plan = await _testPlans.GetByNumberAsync(projectId, int.Parse(match.Groups[1].Value));
        return plan is null ? null : Describe(plan);
    }

    public async Task<ResourceDescriptor?> RefreshAsync(ResourceRefSnapshot current, CancellationToken ct)
    {
        if (!long.TryParse(current.ExternalId, out var id))
        {
            return null;
        }
        var plan = await _testPlans.GetByIdAsync(id);
        if (plan is null)
        {
            return new ResourceDescriptor
            {
                Provider = ProviderKey,
                Kind = "testplan",
                Uri = current.Uri,
                Title = current.Title,
                ExternalId = current.ExternalId,
                Status = "missing",
                Synced = true,
            };
        }
        return Describe(plan);
    }

    public async Task<IReadOnlyList<ResourceSearchHit>> SearchAsync(string query, long projectId, CancellationToken ct)
    {
        // Projects hold few test plans; an in-memory filter keeps the repository lean.
        var term = query.Trim();
        var all = await _testPlans.GetByProjectAsync(projectId);
        return all
            .Where(t =>
                t.Title.Contains(term, System.StringComparison.OrdinalIgnoreCase) ||
                $"TST-{t.Number}".Contains(term, System.StringComparison.OrdinalIgnoreCase))
            .Take(5)
            .Select(t => new ResourceSearchHit { Input = $"TST-{t.Number}", Descriptor = Describe(t) })
            .ToList();
    }

    internal static ResourceDescriptor Describe(TestPlan plan) => new()
    {
        Provider = ProviderKey,
        Kind = "testplan",
        Uri = $"agileplanner://testplan/{plan.Id}",
        Title = $"TST-{plan.Number} · {plan.Title}",
        ExternalId = plan.Id.ToString(),
        Status = plan.Status,
        Synced = true,
    };
}
