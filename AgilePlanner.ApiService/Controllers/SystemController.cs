using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using AgilePlanner.Dtos.Account;
using AgilePlanner.Dtos.Plugins;
using AgilePlanner.PluginSdk;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// System-level administration, restricted to system admins (the Keycloak realm role
/// "admin" - held by the seeded default admin). Today: dynamically loaded plugins and their
/// enable/disable toggles, which take effect immediately (the PluginGate filters per request).
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/system")]
public class SystemController(
    ApplicationDbContext db,
    IEnumerable<IResourceProvider> allProviders,
    Resources.PluginGrantStore grants) : PlannerControllerBase
{
    /// <summary>
    /// Projects a catalogued plugin plus its capability request and approval state.
    /// </summary>
    private async Task<PluginStateDto> ToDtoAsync(Resources.LoadedPlugin plugin, bool enabled, CancellationToken ct)
    {
        var manifest = plugin.Capabilities;
        var grant = await grants.GetSystemGrantAsync(plugin.Name, ct);
        return new PluginStateDto
        {
            Name = plugin.Name,
            AssemblyName = plugin.AssemblyName,
            Enabled = enabled,
            // Three parts: assembly versions are always four, and the fourth is noise here.
            Version = plugin.Assembly.GetName().Version?.ToString(3),
            // The unfiltered provider set - the gate would hide disabled plugins' providers.
            ProviderKeys = allProviders
                .Where(p => p.GetType().Assembly == plugin.Assembly)
                .Select(p => p.Key)
                .ToList(),
            RequiredCapabilities = manifest?.Required.ToList() ?? [],
            OptionalCapabilities = manifest?.Optional.ToList() ?? [],
            RequiresSystemActor = manifest?.RequiresSystemActor ?? false,
            CapabilityRationale = manifest?.Rationale,
            // What the plugin can ACTUALLY use, not the raw stored row - an unreviewed plugin holds
            // its install grant, and a page that showed those as ungranted would contradict the
            // authorizer.
            GrantedCapabilities = [.. await grants.SystemApprovedAsync(plugin.Name, ct)],
            // Nobody has decided yet: these came from installing it (D3). Worth saying, or the page
            // implies an approval that never happened.
            AutoGranted = grant.ApprovedFingerprint is null && manifest is not null && manifest.All.Count > 0,
            CapabilitiesNeedingApproval = [.. (manifest?.All ?? [])
                .Where(PluginCapabilities.NeedsExplicitApproval)],
            // Only meaningful once someone HAS approved: the plugin now asks for something else, and
            // the difference stays denied until they look again.
            NeedsReapproval = manifest is not null
                && manifest.All.Count > 0
                && grant.ApprovedFingerprint is not null
                && grant.ApprovedFingerprint != manifest.Fingerprint(),
        };
    }

    [HttpGet("plugins")]
    public async Task<IActionResult> GetPlugins()
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }

        var disabled = await DisabledPluginNamesAsync();
        var result = new List<PluginStateDto>();
        foreach (var plugin in PluginCatalog.Plugins)
        {
            result.Add(await ToDtoAsync(plugin, !disabled.Contains(plugin.Name), HttpContext.RequestAborted));
        }
        return Ok(result);
    }

    [HttpPut("plugins/{name}")]
    public async Task<IActionResult> SetPluginEnabled(string name, SetPluginEnabledDto dto)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        var plugin = PluginCatalog.FindByName(name);
        if (plugin is null)
        {
            return NotFound();
        }

        var key = $"{PluginGate.KeyPrefix}{plugin.Name}{PluginGate.KeySuffix}";
        var setting = await db.SystemSettings.FirstOrDefaultAsync(s => s.Key == key);
        if (setting is null)
        {
            setting = new SystemSetting { Key = key };
            db.SystemSettings.Add(setting);
        }
        setting.Value = dto.Enabled ? "true" : "false";
        setting.UpdatedAt = DateTime.UtcNow;
        setting.UpdatedByName = CurrentUser;
        await db.SaveChangesAsync();

        return Ok(await ToDtoAsync(plugin, dto.Enabled, HttpContext.RequestAborted));
    }

    /// <summary>
    /// Approves what a plugin may do with core data. Approval is recorded against the plugin's
    /// CURRENT capability request, so an upgrade that starts asking for more cannot inherit this
    /// consent - it needs approving again (Specs/PluginDataAccess.md section C).
    /// </summary>
    [HttpPut("plugins/{name}/grants")]
    public async Task<IActionResult> SetPluginGrants(string name, SetPluginGrantsDto dto)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        var plugin = PluginCatalog.FindByName(name);
        if (plugin is null)
        {
            return NotFound();
        }

        // Anything the plugin never declared is dropped rather than stored: the manifest is a hard
        // ceiling, so a stale or hand-edited grant row can never conjure access.
        await grants.SetSystemGrantAsync(plugin.Name, dto.Capabilities, CurrentUser, HttpContext.RequestAborted);

        var disabled = await DisabledPluginNamesAsync();
        return Ok(await ToDtoAsync(plugin, !disabled.Contains(plugin.Name), HttpContext.RequestAborted));
    }

    // ---- Users (creator permissions) ----
    // System admins assign PROJECT_CREATOR / PROGRAM_CREATOR here; system admins themselves
    // hold both implicitly (enforced at the create endpoints, not stored on the row).
    [HttpGet("users")]
    public async Task<IActionResult> GetUsers([FromServices] Services.Interfaces.IUserService users)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        return Ok(await users.GetAllAsync());
    }

    [HttpPut("users/{id:guid}/permissions")]
    public async Task<IActionResult> SetUserPermissions(
        Guid id, SetUserPermissionsDto dto, [FromServices] Services.Interfaces.IUserService users)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        var updated = await users.SetCreatorPermissionsAsync(id, dto);
        return updated is null ? NotFound() : Ok(updated);
    }

    // ---- System health (Specs/Telemetry.md) ----

    /// <summary>
    /// Everything the System health tab renders, in one call.
    /// </summary>
    /// <remarks>
    /// One endpoint rather than one per panel. The panels are read together, the expensive part is
    /// reaching Prometheus at all, and a page that fires eight requests takes eight timeouts to
    /// report that the metrics store is down.
    /// </remarks>
    [HttpGet("health")]
    public async Task<IActionResult> GetSystemHealth([FromServices] SystemHealthReader reader)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        return Ok(await reader.ReadAsync(HttpContext.RequestAborted));
    }

    /// <summary>
    /// Turns the System health tab on or off for this instance.
    /// </summary>
    /// <remarks>
    /// This governs the VIEW, and nothing else. Collection is decided by the chart and read once at
    /// startup, so an administrator cannot switch it on from here - which is exactly why the
    /// endpoint above reports whether it was configured rather than leaving the tab to imply it
    /// (Specs/Telemetry.md section 7).
    /// </remarks>
    [HttpPut("health")]
    public async Task<IActionResult> SetSystemHealthEnabled(
        SetSystemHealthEnabledDto dto, [FromServices] SystemHealthReader reader)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        var setting = await db.SystemSettings
            .FirstOrDefaultAsync(s => s.Key == SystemHealthReader.SettingKey);
        if (setting is null)
        {
            setting = new SystemSetting { Key = SystemHealthReader.SettingKey };
            db.SystemSettings.Add(setting);
        }
        setting.Value = dto.Enabled ? "true" : "false";
        setting.UpdatedAt = DateTime.UtcNow;
        setting.UpdatedByName = CurrentUser;
        await db.SaveChangesAsync();

        return Ok(await reader.ReadAsync(HttpContext.RequestAborted));
    }

    private async Task<HashSet<string>> DisabledPluginNamesAsync()
    {
        var keys = await db.SystemSettings
            .Where(s => s.Key.StartsWith(PluginGate.KeyPrefix) && s.Key.EndsWith(PluginGate.KeySuffix) && s.Value == "false")
            .Select(s => s.Key)
            .ToListAsync();
        return keys
            .Select(k => k[PluginGate.KeyPrefix.Length..^PluginGate.KeySuffix.Length])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
