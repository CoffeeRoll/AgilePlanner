using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using AgilePlanner.Dtos.Account;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// The partner-apps menu: the links in the waffle beside the product name (AP-25).
/// </summary>
/// <remarks>
/// Stored as ONE JSON value in SystemSettings rather than a table of its own. The list is always
/// read and written whole, its order is the order of the array, and nothing ever asks about a
/// single entry - so a table would buy a migration, an entity, a repository and an ordering column
/// to express a list. The same argument that puts a banner's segments in a JSON column.
/// <para>
/// A provider entry resolves its url from configuration at read time, which is the point of having
/// them: the chart already supplies the public address of every companion it deploys, so a link
/// that follows configuration cannot go stale when a hostname changes, and a copy typed by hand
/// always can.
/// </para>
/// </remarks>
public class PartnerAppsStore(ApplicationDbContext db, IConfiguration configuration)
{
    /// <summary>The settings key holding the menu.</summary>
    public const string SettingKey = "nav:partnerApps";

    /// <summary>
    /// The configuration section the companions' public addresses arrive in, as
    /// <c>ResourceProviders__Gitea__PublicUrl</c> and friends.
    /// </summary>
    private const string ProvidersSection = "ResourceProviders";

    private const string PublicUrlKey = "PublicUrl";

    /// <summary>
    /// Entries per menu. Not a product limit so much as a shape one: a waffle is a short list
    /// somebody scans, and a hundred links in it is a navigation problem rather than navigation.
    /// </summary>
    private const int MaxApps = 50;

    private const int MaxLabelLength = 60;

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>
    /// The provider keys this deployment configures a public url for.
    /// </summary>
    /// <remarks>
    /// Enumerated from configuration rather than listed in code, so a companion the chart starts
    /// supplying becomes available here with no change on this side, and one it stops supplying
    /// disappears rather than lingering as a dead option.
    /// </remarks>
    public IReadOnlyList<string> AvailableProviders() =>
        [.. configuration.GetSection(ProvidersSection).GetChildren()
            .Where(p => !string.IsNullOrWhiteSpace(p[PublicUrlKey]))
            .Select(p => p.Key)
            .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)];

    private string? ResolveProviderUrl(string provider) =>
        configuration[$"{ProvidersSection}:{provider}:{PublicUrlKey}"] is { } url
        && !string.IsNullOrWhiteSpace(url)
            ? url.Trim()
            : null;

    /// <summary>
    /// The stored entries, with provider urls resolved and unresolved ones explained.
    /// </summary>
    public async Task<List<PartnerAppDto>> ReadAsync(CancellationToken ct)
    {
        var setting = await db.SystemSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Key == SettingKey, ct);
        if (setting is null || string.IsNullOrWhiteSpace(setting.Value))
        {
            return [];
        }

        List<StoredApp>? stored;
        try
        {
            stored = JsonSerializer.Deserialize<List<StoredApp>>(setting.Value, Json);
        }
        catch (JsonException)
        {
            // A value somebody edited by hand into something unparseable should cost the menu, not
            // the page it sits on. Returning empty renders no waffle; throwing renders no app.
            return [];
        }

        return [.. (stored ?? []).Select(Describe)];
    }

    private PartnerAppDto Describe(StoredApp app)
    {
        var dto = new PartnerAppDto
        {
            Label = app.Label ?? string.Empty,
            Provider = app.Provider,
            Enabled = app.Enabled,
        };

        if (string.IsNullOrWhiteSpace(app.Provider))
        {
            dto.Url = app.Url;
            dto.Resolved = !string.IsNullOrWhiteSpace(app.Url);
            dto.Detail = dto.Resolved ? null : "This entry has no address.";
            return dto;
        }

        dto.Url = ResolveProviderUrl(app.Provider);
        dto.Resolved = dto.Url is not null;
        dto.Detail = dto.Resolved
            ? null
            : $"This deployment does not configure a public address for {app.Provider}.";
        return dto;
    }

    /// <summary>
    /// What a reader should see: enabled entries that currently have somewhere to go.
    /// </summary>
    /// <remarks>
    /// Filtered here rather than in the browser, because an unresolved entry is not a style
    /// question: a menu item that goes nowhere is worse than one that is absent, and the client
    /// has no way to know whether a missing url is a misconfiguration or a deliberate blank.
    /// </remarks>
    public async Task<List<PartnerAppDto>> ReadVisibleAsync(CancellationToken ct) =>
        [.. (await ReadAsync(ct)).Where(a => a.Enabled && a.Resolved)];

    /// <summary>
    /// Replaces the menu, or explains why it was refused.
    /// </summary>
    public async Task<string?> SaveAsync(SavePartnerAppsDto dto, string author, CancellationToken ct)
    {
        var available = AvailableProviders();
        var stored = new List<StoredApp>();

        foreach (var app in dto.Apps ?? [])
        {
            var label = (app.Label ?? string.Empty).Trim();
            if (label.Length == 0)
            {
                // Dropped rather than refused: an empty row at the end of the editor is a list
                // being filled in, not a mistake worth reporting.
                continue;
            }
            if (label.Length > MaxLabelLength)
            {
                return $"A name may be at most {MaxLabelLength} characters.";
            }

            var provider = string.IsNullOrWhiteSpace(app.Provider) ? null : app.Provider.Trim();
            var url = string.IsNullOrWhiteSpace(app.Url) ? null : app.Url.Trim();

            if (provider is not null && url is not null)
            {
                return $"\"{label}\" has both an address and a deployment app. It can follow one or the other.";
            }
            if (provider is null && url is null)
            {
                return $"\"{label}\" needs either an address or a deployment app to point at.";
            }
            if (provider is not null && !available.Contains(provider, StringComparer.OrdinalIgnoreCase))
            {
                return $"This deployment does not configure a public address for {provider}.";
            }
            if (url is not null && !IsSafeUrl(url))
            {
                return "An address must start with http:// or https://.";
            }

            stored.Add(new StoredApp
            {
                Label = label,
                Provider = provider,
                Url = url,
                Enabled = app.Enabled,
            });
        }

        if (stored.Count > MaxApps)
        {
            return $"The menu may hold at most {MaxApps} apps.";
        }

        var setting = await db.SystemSettings.FirstOrDefaultAsync(s => s.Key == SettingKey, ct);
        if (setting is null)
        {
            setting = new SystemSetting { Key = SettingKey };
            db.SystemSettings.Add(setting);
        }
        setting.Value = JsonSerializer.Serialize(stored, Json);
        setting.UpdatedAt = DateTime.UtcNow;
        setting.UpdatedByName = author;
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>
    /// Whether an address is one this menu will send a browser to.
    /// </summary>
    /// <remarks>
    /// http(s) ONLY, and absolute. A partner app is by definition somewhere else, so a relative
    /// path is a mistake rather than a shortcut, and refusing everything but these two schemes
    /// rules out javascript: and data: outright rather than trusting the browser to ignore them in
    /// an href an administrator can set for every user.
    /// </remarks>
    private static bool IsSafeUrl(string url) =>
        (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
         || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        && Uri.TryCreate(url, UriKind.Absolute, out _);

    /// <summary>
    /// The stored shape, which is deliberately not the DTO: it holds what somebody CHOSE, while
    /// the DTO also carries what that currently resolves to.
    /// </summary>
    private sealed class StoredApp
    {
        public string? Label { get; set; }
        public string? Url { get; set; }
        public string? Provider { get; set; }
        public bool Enabled { get; set; } = true;
    }
}
