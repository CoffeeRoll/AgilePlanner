using AgilePlanner.ApiService.Errors;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.PluginSdk;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Reads the configured plugin catalogs (Specs/PluginInstallation.md).
///
/// <para>
/// A catalog describes what is available; the feed stores the bytes. Searching the feed instead
/// was a naming convention doing the work of a contract - it could not say who published a
/// plugin, what it would be able to do, or which versions are usable, and its results depended on
/// how a particular registry happens to index things.
/// </para>
///
/// <para>
/// Catalogs come from two places: the deployment's configuration, which is the operator's
/// baseline and cannot be removed from the app, and ones a system administrator added. The second
/// is allowed because it grants no capability they did not already have - anyone who can install
/// a plugin can already run arbitrary code on this server, and every install is confirmed with
/// its permissions and licence first.
/// </para>
/// </summary>
public sealed class PluginCatalogReader(
    IHttpClientFactory _httpFactory,
    IConfiguration _configuration,
    ApplicationDbContext _db,
    ILogger<PluginCatalogReader> _logger)
{
    /// <summary>
    /// Catalogs the DEPLOYMENT configured (Plugins:Catalogs:0, :1, ...).
    ///
    /// The operator's baseline. Not removable from the app, the same way deployment configuration
    /// is the floor for plugin settings rather than something the UI can delete.
    /// </summary>
    private IReadOnlyList<string> DeploymentCatalogUrls =>
        _configuration.GetSection("Plugins:Catalogs").Get<string[]>() ?? [];

    /// <summary>
    /// Catalogs a system administrator added, on top of the deployment's.
    ///
    /// Adding one decides which publishers this server will offer code from, which is why it is a
    /// system-admin action and audited. It grants no capability they did not already have: anyone
    /// who can install a plugin can already run arbitrary code here, and every install is
    /// confirmed with its permissions and licence first.
    /// </summary>
    private async Task<IReadOnlyList<string>> AddedCatalogUrlsAsync(CancellationToken ct)
    {
        try
        {
            return await _db.PluginCatalogSources.Select(c => c.Url).ToListAsync(ct);
        }
        catch (Exception ex)
        {
            // Before the migration has run, or the database is unreachable. The deployment's own
            // catalogs still work, which is the more important half.
            _logger.LogError(ex, "Could not read added plugin catalogs.");
            return [];
        }
    }

    /// <summary>
    /// The plugin SDK major this server provides. Compatibility is decided HERE rather than in the
    /// browser: the same rule in two places is one rule and one copy that can drift, and the copy
    /// in the browser is the one that drifts unnoticed.
    /// </summary>
    private static int HostSdkMajor =>
        typeof(IAgilePlannerPlugin).Assembly.GetName().Version?.Major ?? 1;

    /// <param name="Locked">Configured by the deployment, so the UI must not offer to remove it.</param>
    public sealed record CatalogSource(
        string Url, string? Name, string? Publisher, bool Read, string? Error, bool Locked);

    public sealed record CatalogCapabilities(
        IReadOnlyList<string> Required, IReadOnlyList<string> Optional,
        bool RequiresSystemActor, string? Rationale);

    public sealed record CatalogVersion(
        string Version,
        string Sdk,
        bool Compatible,
        ApiError? IncompatibleReason,
        string? License,
        string? LicenseUrl,
        string? Integrity,
        bool HasFrontend,
        bool OwnsTables,
        bool Deprecated,
        CatalogCapabilities Capabilities);

    public sealed record CatalogPlugin(
        string Id, string Name, string Summary, string? Source,
        string CatalogName, string? Publisher,
        IReadOnlyList<CatalogVersion> Versions)
    {
        /// <summary>
        /// Newest usable version, which is what an install should default to - not the
        /// newest, which may need a server upgrade first.
        /// </summary>
        public CatalogVersion? LatestCompatible => Versions.FirstOrDefault(v => v.Compatible && !v.Deprecated);
    }

    public sealed record CatalogRead(IReadOnlyList<CatalogSource> Sources, IReadOnlyList<CatalogPlugin> Plugins);

    /// <summary>
    /// Everything the configured catalogs offer, plus how each catalog fared.
    ///
    /// A catalog that could not be read is REPORTED, never dropped: showing fewer plugins is
    /// indistinguishable from a plugin having been withdrawn, and sends an administrator looking
    /// in entirely the wrong place. One bad catalog never hides the others.
    /// </summary>
    public async Task<CatalogRead> ReadAsync(CancellationToken ct)
    {
        var sources = new List<CatalogSource>();
        var plugins = new List<CatalogPlugin>();
        var client = _httpFactory.CreateClient("plugin-installer");

        var deployment = DeploymentCatalogUrls.Where(u => !string.IsNullOrWhiteSpace(u)).ToList();
        // Deployment first, and added ones that repeat a deployment URL are ignored rather than
        // listed twice - otherwise every plugin in that catalog would appear twice.
        var all = deployment
            .Concat((await AddedCatalogUrlsAsync(ct)).Where(u => !deployment.Contains(u, StringComparer.OrdinalIgnoreCase)))
            .ToList();

        foreach (var url in all)
        {
            var locked = deployment.Contains(url, StringComparer.OrdinalIgnoreCase);
            try
            {
                using var document = JsonDocument.Parse(await client.GetStringAsync(url, ct));
                var root = document.RootElement;

                var name = Text(root, "name") ?? url;
                var publisher = root.TryGetProperty("publisher", out var pub) ? Text(pub, "name") : null;
                sources.Add(new CatalogSource(url, name, publisher, Read: true, Error: null, locked));

                if (!root.TryGetProperty("plugins", out var entries))
                {
                    continue;
                }
                foreach (var entry in entries.EnumerateArray())
                {
                    var plugin = ReadPlugin(entry, name, publisher);
                    if (plugin is not null)
                    {
                        plugins.Add(plugin);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not read the plugin catalog at {Url}", url);
                sources.Add(new CatalogSource(url, Name: null, Publisher: null, Read: false, Error: ex.Message, locked));
            }
        }

        return new CatalogRead(sources, plugins);
    }

    /// <summary>
    /// The catalog entry for one plugin version, or null if either is unknown. Used by
    /// install, which will not fetch anything a catalog does not describe.
    /// </summary>
    public async Task<(CatalogPlugin Plugin, CatalogVersion Version)?> FindAsync(
        string id, string? version, CancellationToken ct)
    {
        var catalog = await ReadAsync(ct);
        var plugin = catalog.Plugins.FirstOrDefault(
            p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
        if (plugin is null)
        {
            return null;
        }

        var match = version is null
            ? plugin.LatestCompatible
            : plugin.Versions.FirstOrDefault(v => v.Version == version);
        return match is null ? null : (plugin, match);
    }

    private CatalogPlugin? ReadPlugin(JsonElement entry, string catalogName, string? publisher)
    {
        var id = Text(entry, "id");
        if (string.IsNullOrWhiteSpace(id))
        {
            _logger.LogWarning("A catalog entry has no id and was ignored.");
            return null;
        }

        // Named in each incompatible version's reason, which is a whole sentence on its own.
        var name = Text(entry, "name") ?? id!;
        var versions = new List<CatalogVersion>();
        if (entry.TryGetProperty("versions", out var list))
        {
            versions.AddRange(list.EnumerateArray().Select(v => ReadVersion(v, name)).Where(v => v is not null)!);
        }

        return new CatalogPlugin(
            id!,
            name,
            Text(entry, "summary") ?? "",
            Text(entry, "source"),
            catalogName,
            publisher,
            versions);
    }

    private CatalogVersion? ReadVersion(JsonElement entry, string pluginName)
    {
        var version = Text(entry, "version");
        if (string.IsNullOrWhiteSpace(version))
        {
            return null;
        }

        var sdk = Text(entry, "sdk") ?? "";
        var (compatible, reason) = EvaluateCompatibility(pluginName, version!, sdk);

        string? license = null, licenseUrl = null;
        if (entry.TryGetProperty("license", out var lic) && lic.ValueKind == JsonValueKind.Object)
        {
            license = Text(lic, "expression");
            licenseUrl = Text(lic, "url");
        }

        var capabilities = new CatalogCapabilities([], [], false, null);
        if (entry.TryGetProperty("capabilities", out var caps) && caps.ValueKind == JsonValueKind.Object)
        {
            capabilities = new CatalogCapabilities(
                Strings(caps, "required"),
                Strings(caps, "optional"),
                caps.TryGetProperty("requiresSystemActor", out var sa) && sa.ValueKind == JsonValueKind.True,
                Text(caps, "rationale"));
        }

        return new CatalogVersion(
            version!, sdk, compatible, reason, license, licenseUrl,
            Text(entry, "integrity"),
            Flag(entry, "hasFrontend"),
            Flag(entry, "ownsTables"),
            Flag(entry, "deprecated"),
            capabilities);
    }

    /// <summary>
    /// Whether this server can run a plugin built against <paramref name="sdk"/>, and if not, a
    /// coded sentence saying why.
    ///
    /// The reason travels with the answer because the UI shows incompatible versions rather than
    /// hiding them - an administrator looking for a version they know exists would otherwise
    /// conclude the catalog was broken.
    /// </summary>
    private static (bool Compatible, ApiError? Reason) EvaluateCompatibility(string name, string version, string sdk)
    {
        // "^1" is what the generator writes; "1" and "~1" mean the same major.
        var major = System.Text.RegularExpressions.Regex.Match(sdk.Trim(), @"^[\^~]?(\d+)$");
        if (!major.Success)
        {
            return (false, PluginErrors.SdkUnreadable(name, version, sdk));
        }

        var wanted = int.Parse(major.Groups[1].Value);
        return wanted == HostSdkMajor
            ? (true, null)
            : (false, wanted > HostSdkMajor
                ? PluginErrors.SdkNewer(name, version, wanted, HostSdkMajor)
                : PluginErrors.SdkOlder(name, version, wanted, HostSdkMajor));
    }

    private static string? Text(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    private static bool Flag(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static IReadOnlyList<string> Strings(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String)
                   .Select(v => v.GetString()!).ToList()
            : [];
}
