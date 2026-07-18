using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using AgilePlanner.Dtos.Account;
using AgilePlanner.PluginSdk;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// System-level administration, restricted to system admins (the Keycloak realm role
/// "admin" — held by the seeded default admin). Today: dynamically loaded plugins and their
/// enable/disable toggles, which take effect immediately (the PluginGate filters per request).
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/system")]
public class SystemController(
    ApplicationDbContext db,
    IEnumerable<IResourceProvider> allProviders) : PlannerControllerBase
{
    [HttpGet("plugins")]
    public async Task<IActionResult> GetPlugins()
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }

        var disabled = await DisabledPluginNamesAsync();
        var result = PluginCatalog.Plugins.Select(plugin => new PluginStateDto
        {
            Name = plugin.Name,
            AssemblyName = plugin.AssemblyName,
            Enabled = !disabled.Contains(plugin.Name),
            // The unfiltered provider set — the gate would hide disabled plugins' providers.
            ProviderKeys = allProviders
                .Where(p => p.GetType().Assembly == plugin.Assembly)
                .Select(p => p.Key)
                .ToList(),
        }).ToList();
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

        return Ok(new PluginStateDto
        {
            Name = plugin.Name,
            AssemblyName = plugin.AssemblyName,
            Enabled = dto.Enabled,
            ProviderKeys = allProviders
                .Where(p => p.GetType().Assembly == plugin.Assembly)
                .Select(p => p.Key)
                .ToList(),
        });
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
