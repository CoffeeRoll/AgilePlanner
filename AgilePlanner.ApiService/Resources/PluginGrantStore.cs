using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.PluginSdk;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// What a system admin has approved for a plugin, and against which manifest.
/// </summary>
public sealed record PluginSystemGrant(IReadOnlyList<string> Capabilities, string? ApprovedFingerprint)
{
    public static readonly PluginSystemGrant None = new([], null);
}

/// <summary>
/// One project's plugin settings, stored in <c>Project.PluginConfig</c> (jsonb).
/// </summary>
public sealed record PluginProjectSettings(IReadOnlyList<string> Withheld, bool SystemActorAllowed)
{
    public static readonly PluginProjectSettings Default = new([], false);
}

/// <summary>
/// Reads and writes plugin capability grants (Specs/PluginDataAccess.md section C). Two tiers that can only
/// narrow:
/// <list type="bullet">
///   <item><b>System</b> (<c>SystemSettings</c>): may this plugin ever use this capability - the ceiling.</item>
///   <item><b>Project</b> (<c>Project.PluginConfig</c>): withhold capabilities the system granted, and
///     the <b>system-actor opt-in</b>, which is off unless this project says otherwise.</item>
/// </list>
/// The manifest is a hard ceiling above both: a capability the plugin never declared is never
/// granted, so an edited settings row cannot conjure access.
/// </summary>
public sealed class PluginGrantStore(ApplicationDbContext _db) : IPluginGrantStore
{
    public const string GrantsSuffix = ":grants";
    public const string FingerprintSuffix = ":grants:manifest";

    /// <summary>
    /// Key under which a plugin's settings live inside a project's PluginConfig blob.
    /// </summary>
    private const string ProjectConfigRoot = "plugins";

    // Grants don't change mid-request, and a single scoped query authorizes once per project - which
    // without this is two round trips per project, every time. Scoped lifetime, so the memo lives and
    // dies with the request; writes below clear it.
    private readonly Dictionary<string, PluginSystemGrant> _systemGrants = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Plugin, long Project), PluginProjectSettings> _projectSettings = [];

    // ---- reads used by the authorizer ----

    public async Task<bool> HasCapabilityAsync(string pluginName, long projectId, string capability, CancellationToken ct)
    {
        var effective = await EffectiveCapabilitiesAsync(pluginName, projectId, ct);
        return effective.Contains(capability, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<bool> IsSystemActorAllowedAsync(string pluginName, long projectId, CancellationToken ct)
    {
        // The plugin must have DECLARED it (otherwise the toggle is meaningless) and the project
        // must have opted in. Default is off - see D1.
        var manifest = PluginCatalog.FindByName(pluginName)?.Capabilities;
        if (manifest?.RequiresSystemActor != true)
        {
            return false;
        }
        var settings = await GetProjectSettingsAsync(pluginName, projectId, ct);
        return settings.SystemActorAllowed;
    }

    /// <summary>
    /// What the SYSTEM tier allows this plugin - the ceiling a project can only narrow. The one
    /// definition of it, so the authorizer and the settings page can't tell different stories.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A plugin nobody has reviewed gets <see cref="PluginCapabilityManifest.GrantedOnInstall"/>:
    /// installing it is the consent (Specs/PluginDataAccess.md D3). Plugins are enabled the moment
    /// they load - routes, own database schema, in-process code - so withholding "may read a card"
    /// from something already trusted with all that protected nothing and broke working features.
    /// </para>
    /// <para>
    /// Once an admin HAS decided, their decision stands and is never recomputed: revoking everything
    /// leaves an empty stored grant, which must not spring back to the install set on next load.
    /// That is why "never reviewed" is a null fingerprint rather than an empty capability list.
    /// </para>
    /// <para>
    /// Intersecting with the current manifest is what makes an upgrade safe: a newly-declared
    /// capability is simply absent from a stored grant, so it stays denied until approved, while
    /// everything already consented to keeps working. (Zeroing the whole grant on any manifest
    /// change instead would make adding one capability revoke all the others, and every working
    /// plugin that asked for something new would go dark at once.)
    /// </para>
    /// </remarks>
    public async Task<IReadOnlyList<string>> SystemApprovedAsync(string pluginName, CancellationToken ct)
    {
        var manifest = PluginCatalog.FindByName(pluginName)?.Capabilities;
        if (manifest is null)
        {
            return []; // declared nothing -> gets nothing
        }

        var granted = await GetSystemGrantAsync(pluginName, ct);
        var baseline = granted.ApprovedFingerprint is null
            ? manifest.GrantedOnInstall   // nobody has looked yet
            : granted.Capabilities;       // an admin decided; that decision stands

        return [.. manifest.All.Where(c => baseline.Contains(c, StringComparer.OrdinalIgnoreCase))];
    }

    /// <summary>
    /// Whether an admin has ever recorded a decision for this plugin. False means its
    /// capabilities come from the install-time grant, which is worth saying out loud in the UI.
    /// </summary>
    public async Task<bool> HasBeenReviewedAsync(string pluginName, CancellationToken ct)
        => (await GetSystemGrantAsync(pluginName, ct)).ApprovedFingerprint is not null;

    /// <summary>
    /// The capabilities this plugin may actually use in this project:
    /// <c>system-approved and not-withheld-by-project</c>.
    /// </summary>
    public async Task<IReadOnlyList<string>> EffectiveCapabilitiesAsync(
        string pluginName, long projectId, CancellationToken ct)
    {
        var approved = await SystemApprovedAsync(pluginName, ct);
        if (approved.Count == 0)
        {
            return [];
        }

        var withheld = (await GetProjectSettingsAsync(pluginName, projectId, ct)).Withheld;
        return [.. approved.Where(c => !withheld.Contains(c, StringComparer.OrdinalIgnoreCase))];
    }

    // ---- system tier ----

    public async Task<PluginSystemGrant> GetSystemGrantAsync(string pluginName, CancellationToken ct)
    {
        if (_systemGrants.TryGetValue(pluginName, out var memo))
        {
            return memo;
        }

        var keys = new[] { GrantsKey(pluginName), FingerprintKey(pluginName) };
        var rows = await _db.SystemSettings.Where(s => keys.Contains(s.Key)).ToListAsync(ct);
        var caps = rows.FirstOrDefault(r => r.Key == GrantsKey(pluginName))?.Value ?? "";
        var fingerprint = rows.FirstOrDefault(r => r.Key == FingerprintKey(pluginName))?.Value;

        var grant = new PluginSystemGrant(
            caps.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            string.IsNullOrWhiteSpace(fingerprint) ? null : fingerprint);

        _systemGrants[pluginName] = grant;
        return grant;
    }

    /// <summary>
    /// Approves a set of capabilities against the plugin's CURRENT manifest. Anything the
    /// plugin didn't declare is dropped rather than stored.
    /// </summary>
    public async Task<PluginSystemGrant> SetSystemGrantAsync(
        string pluginName, IReadOnlyList<string> capabilities, string approvedBy, CancellationToken ct)
    {
        var manifest = PluginCatalog.FindByName(pluginName)?.Capabilities ?? new PluginCapabilityManifest();
        var clamped = manifest.All
            .Where(c => capabilities.Contains(c, StringComparer.OrdinalIgnoreCase))
            .ToList();

        await UpsertSettingAsync(GrantsKey(pluginName), string.Join(",", clamped), approvedBy, ct);
        await UpsertSettingAsync(FingerprintKey(pluginName), manifest.Fingerprint(), approvedBy, ct);
        await _db.SaveChangesAsync(ct);

        var grant = new PluginSystemGrant(clamped, manifest.Fingerprint());
        _systemGrants[pluginName] = grant;
        return grant;
    }

    private static string GrantsKey(string pluginName) => $"{PluginGate.KeyPrefix}{pluginName}{GrantsSuffix}";
    private static string FingerprintKey(string pluginName) => $"{PluginGate.KeyPrefix}{pluginName}{FingerprintSuffix}";

    private async Task UpsertSettingAsync(string key, string value, string by, CancellationToken ct)
    {
        var setting = await _db.SystemSettings.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (setting is null)
        {
            setting = new DataAccess.PlannerContext.Entities.Account.SystemSetting { Key = key };
            _db.SystemSettings.Add(setting);
        }
        setting.Value = value;
        setting.UpdatedAt = DateTime.UtcNow;
        setting.UpdatedByName = by;
    }

    // ---- project tier (Project.PluginConfig jsonb) ----

    public async Task<PluginProjectSettings> GetProjectSettingsAsync(
        string pluginName, long projectId, CancellationToken ct)
    {
        if (_projectSettings.TryGetValue((pluginName, projectId), out var memo))
        {
            return memo;
        }

        var raw = await _db.Projects.Where(p => p.Id == projectId)
            .Select(p => p.PluginConfig)
            .FirstOrDefaultAsync(ct);

        var settings = ReadProjectSettings(raw, pluginName);
        _projectSettings[(pluginName, projectId)] = settings;
        return settings;
    }

    public async Task<PluginProjectSettings> SetProjectSettingsAsync(
        string pluginName, long projectId, PluginProjectSettings settings, CancellationToken ct)
    {
        var project = await _db.Projects.FirstOrDefaultAsync(p => p.Id == projectId, ct)
            ?? throw new InvalidOperationException($"Project {projectId} not found.");

        var root = project.PluginConfig is null
            ? new JsonObject()
            : JsonNode.Parse(project.PluginConfig.RootElement.GetRawText()) as JsonObject ?? new JsonObject();

        if (root[ProjectConfigRoot] is not JsonObject plugins)
        {
            plugins = new JsonObject();
            root[ProjectConfigRoot] = plugins;
        }

        // Only the plugin's own slice is rewritten; other plugins' settings are left alone.
        plugins[pluginName] = new JsonObject
        {
            ["withheld"] = new JsonArray([.. settings.Withheld.Select(w => JsonValue.Create(w))]),
            ["systemActor"] = settings.SystemActorAllowed,
        };

        project.PluginConfig = JsonDocument.Parse(root.ToJsonString());
        project.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        _projectSettings[(pluginName, projectId)] = settings;
        return settings;
    }

    /// <summary>
    /// Parsing is deliberately forgiving: malformed config must fail CLOSED (no grants,
    /// no system actor), never throw a project's whole page over.
    /// </summary>
    public static PluginProjectSettings ReadProjectSettings(JsonDocument? config, string pluginName)
    {
        if (config is null)
        {
            return PluginProjectSettings.Default;
        }
        try
        {
            var root = JsonNode.Parse(config.RootElement.GetRawText()) as JsonObject;
            if (root?[ProjectConfigRoot] is not JsonObject plugins || plugins[pluginName] is not JsonObject mine)
            {
                return PluginProjectSettings.Default;
            }
            var withheld = (mine["withheld"] as JsonArray)?
                .Select(n => n?.GetValue<string>())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s!)
                .ToList() ?? [];
            var systemActor = mine["systemActor"]?.GetValue<bool>() ?? false;
            return new PluginProjectSettings(withheld, systemActor);
        }
        catch
        {
            return PluginProjectSettings.Default;
        }
    }
}
