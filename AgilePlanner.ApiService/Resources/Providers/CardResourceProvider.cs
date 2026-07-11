using AgilePlanner.PluginSdk;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources.Providers;

/// <summary>
/// Resolves internal work items by their Jira-style ref ("AGP-42"). Same-project only, so the
/// project-membership check on the owning card covers the referenced card too. This makes cards
/// first-class nodes of the reference graph alongside external resources.
/// </summary>
public partial class CardResourceProvider(ApplicationDbContext _db) : IResourceProvider
{
    public const string ProviderKey = "card";

    [GeneratedRegex(@"^([A-Za-z][A-Za-z0-9]{0,9})-(\d{1,9})$")]
    private static partial Regex RefPattern();

    public string Key => ProviderKey;
    public string DisplayName => "Work item";
    public int Priority => 10;
    public IReadOnlyList<string> Kinds => ["card"];
    public string InputHint => "A work item ref like AGP-42 (same project)";

    public bool CanResolve(string input) => RefPattern().IsMatch(input);

    public async Task<ResourceDescriptor?> ResolveAsync(string input, long projectId, CancellationToken ct)
    {
        var match = RefPattern().Match(input);
        if (!match.Success)
        {
            return null;
        }

        var key = match.Groups[1].Value.ToUpperInvariant();
        var number = long.Parse(match.Groups[2].Value);

        var project = await _db.Projects.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == projectId && !p.IsDeleted, ct);
        if (project is null || !string.Equals(project.Key, key, StringComparison.OrdinalIgnoreCase))
        {
            return null; // unknown key or cross-project ref — let other providers try
        }

        var card = await _db.Cards.AsNoTracking()
            .FirstOrDefaultAsync(c => c.ProjectId == projectId && c.Number == number && !c.IsDeleted, ct);
        return card is null ? null : Describe(project.Key, card);
    }

    public async Task<ResourceDescriptor?> RefreshAsync(ResourceRefSnapshot current, CancellationToken ct)
    {
        if (!long.TryParse(current.ExternalId, out var cardId))
        {
            return null;
        }
        var card = await _db.Cards.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == cardId, ct);
        if (card is null || card.IsDeleted)
        {
            // Keep the cached title but surface that the card is gone.
            return new ResourceDescriptor
            {
                Provider = ProviderKey,
                Kind = "card",
                Uri = current.Uri,
                Title = current.Title,
                ExternalId = current.ExternalId,
                Status = "missing",
                Synced = true,
            };
        }
        var project = await _db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == card.ProjectId, ct);
        return Describe(project?.Key ?? "", card);
    }

    public async Task<IReadOnlyList<ResourceSearchHit>> SearchAsync(string query, long projectId, CancellationToken ct)
    {
        var project = await _db.Projects.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == projectId && !p.IsDeleted, ct);
        if (project is null)
        {
            return [];
        }

        // Match by title, or by number for "AGP-42" / bare "42" style input.
        var term = query.Trim().ToLowerInvariant();
        var dash = term.LastIndexOf('-');
        int? number = int.TryParse(dash >= 0 ? term[(dash + 1)..] : term, out var parsed) ? parsed : null;

        var cards = await _db.Cards.AsNoTracking()
            .Where(c => c.ProjectId == projectId && !c.IsDeleted &&
                (c.Title.ToLower().Contains(term) || (number != null && c.Number == number)))
            .OrderByDescending(c => c.UpdatedAt)
            .Take(5)
            .ToListAsync(ct);

        return cards.Select(c => new ResourceSearchHit
        {
            Input = $"{project.Key}-{c.Number}",
            Descriptor = Describe(project.Key, c),
        }).ToList();
    }

    private static ResourceDescriptor Describe(string projectKey, Card card) => new()
    {
        Provider = ProviderKey,
        Kind = "card",
        Uri = $"agileplanner://card/{card.Id}",
        Title = $"{projectKey}-{card.Number} · {card.Title}",
        ExternalId = card.Id.ToString(),
        Status = card.State,
        Synced = true,
    };
}
