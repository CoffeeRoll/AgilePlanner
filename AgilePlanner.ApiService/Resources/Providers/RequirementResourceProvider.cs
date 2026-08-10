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
/// Resolves requirement documents by their "REQ-7" ref (same project). Priority sits between
/// the card provider and the URL providers; the REQ prefix is reserved, so a project whose key
/// is literally "REQ" would shadow requirements - an accepted tradeoff.
/// </summary>
public partial class RequirementResourceProvider(IRequirementRepository _requirements) : IResourceProvider
{
    public const string ProviderKey = "requirement";

    [GeneratedRegex(@"^[Rr][Ee][Qq]-(\d{1,9})$")]
    private static partial Regex RefPattern();

    public string Key => ProviderKey;
    public string DisplayName => "Requirement";
    public int Priority => 12;
    public IReadOnlyList<string> Kinds => ["requirement"];
    public string InputHint => "A requirement ref like REQ-7 (same project)";

    public bool CanResolve(string input) => RefPattern().IsMatch(input);

    public async Task<ResourceDescriptor?> ResolveAsync(string input, long projectId, CancellationToken ct)
    {
        var match = RefPattern().Match(input);
        if (!match.Success)
        {
            return null;
        }
        var requirement = await _requirements.GetByNumberAsync(projectId, int.Parse(match.Groups[1].Value));
        return requirement is null ? null : Describe(requirement);
    }

    public async Task<ResourceDescriptor?> RefreshAsync(ResourceRefSnapshot current, CancellationToken ct)
    {
        if (!long.TryParse(current.ExternalId, out var id))
        {
            return null;
        }
        var requirement = await _requirements.GetByIdAsync(id);
        if (requirement is null)
        {
            return new ResourceDescriptor
            {
                Provider = ProviderKey,
                Kind = "requirement",
                Uri = current.Uri,
                Title = current.Title,
                ExternalId = current.ExternalId,
                Status = "missing",
                Synced = true,
            };
        }
        return Describe(requirement);
    }

    public async Task<IReadOnlyList<ResourceSearchHit>> SearchAsync(string query, long projectId, CancellationToken ct)
    {
        // Projects hold few requirements; an in-memory filter keeps the repository lean.
        var term = query.Trim();
        var all = await _requirements.GetByProjectAsync(projectId);
        return all
            .Where(r =>
                r.Title.Contains(term, System.StringComparison.OrdinalIgnoreCase) ||
                $"REQ-{r.Number}".Contains(term, System.StringComparison.OrdinalIgnoreCase))
            .Take(5)
            .Select(r => new ResourceSearchHit { Input = $"REQ-{r.Number}", Descriptor = Describe(r) })
            .ToList();
    }

    internal static ResourceDescriptor Describe(Requirement requirement) => new()
    {
        Provider = ProviderKey,
        Kind = "requirement",
        Uri = $"agileplanner://requirement/{requirement.Id}",
        Title = $"REQ-{requirement.Number} · {requirement.Title}",
        ExternalId = requirement.Id.ToString(),
        Status = requirement.Status,
        Synced = true,
    };
}
