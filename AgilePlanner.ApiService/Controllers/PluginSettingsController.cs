using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Services;
using AgilePlanner.Dtos.Plugins;
using AgilePlanner.PluginSdk;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// Reads and writes plugin settings at both scopes (Specs/FrontendPlugins.md, "Surface").
///
/// <para>
/// One controller for both, because they are the same operation with a different scope and the
/// rules that matter - secrets never leave, undeclared keys are refused - must not be implemented
/// twice. What differs is who may write: system admins for the instance, project admins for a
/// project.
/// </para>
/// </summary>
[ApiController]
[Authorize]
public class PluginSettingsController(
    PluginSettingsStore _store, IProjectAccess _projects) : PlannerControllerBase
{
    // ---- system scope ----------------------------------------------------------------------

    [HttpGet("api/v1/system/plugins/{name}/settings")]
    public async Task<IActionResult> GetSystem(string name, CancellationToken ct)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        return await ReadAsync(name, projectId: null, ct);
    }

    [HttpPut("api/v1/system/plugins/{name}/settings")]
    public async Task<IActionResult> PutSystem(
        string name, SetPluginSettingsDto dto, CancellationToken ct)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        return await WriteAsync(name, projectId: null, dto, ct);
    }

    [HttpDelete("api/v1/system/plugins/{name}/settings/{key}")]
    public async Task<IActionResult> ResetSystem(string name, string key, CancellationToken ct)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        await _store.ResetAsync(name, projectId: null, key, ct);
        return await ReadAsync(name, projectId: null, ct);
    }

    // ---- project scope ---------------------------------------------------------------------

    [HttpGet("api/v1/projects/{projectId:long}/plugins/{name}/settings")]
    public async Task<IActionResult> GetProject(long projectId, string name, CancellationToken ct)
    {
        // Reading is a member's right: a project-scope setting is part of how the project is
        // configured, and hiding it from members would make every "why is this link wrong?"
        // question an admin ticket. Secrets are still never returned.
        if (!await _projects.CanAccessAsync(projectId, User))
        {
            return Forbid();
        }
        return await ReadAsync(name, projectId, ct);
    }

    [HttpPut("api/v1/projects/{projectId:long}/plugins/{name}/settings")]
    public async Task<IActionResult> PutProject(
        long projectId, string name, SetPluginSettingsDto dto, CancellationToken ct)
    {
        if (!await _projects.IsAdminAsync(projectId, User))
        {
            return Forbid();
        }
        return await WriteAsync(name, projectId, dto, ct);
    }

    [HttpDelete("api/v1/projects/{projectId:long}/plugins/{name}/settings/{key}")]
    public async Task<IActionResult> ResetProject(
        long projectId, string name, string key, CancellationToken ct)
    {
        if (!await _projects.IsAdminAsync(projectId, User))
        {
            return Forbid();
        }
        await _store.ResetAsync(name, projectId, key, ct);
        return await ReadAsync(name, projectId, ct);
    }

    // ---- shared ------------------------------------------------------------------------------

    private async Task<IActionResult> ReadAsync(string name, long? projectId, CancellationToken ct)
    {
        var plugin = PluginCatalog.FindByName(name);
        if (plugin is null)
        {
            return NotFound();
        }

        var schema = plugin.Settings ?? new PluginSettingsSchema();
        var resolved = await _store.ResolveAsync(plugin.Name, schema, projectId, ct);
        var scope = projectId is null ? PluginSettingScope.System : PluginSettingScope.Project;

        var fields = resolved
            // Each page shows only the fields it can actually change.
            .Where(r => r.Field.Scope == scope)
            .Select(r => new PluginSettingFieldDto
            {
                Key = r.Field.Key,
                Label = r.Field.Label,
                Kind = r.Field.Kind.ToString(),
                Scope = r.Field.Scope.ToString(),
                Required = r.Field.Required,
                Help = r.Field.Help,
                Options = r.Field.Options?.ToList() ?? [],
                // A secret's value never leaves the server, whatever the caller's role. There is
                // no admin screen that needs to display a stored credential, and every one that
                // does it becomes a way to read it back out.
                Value = r.Field.Kind == PluginSettingKind.Secret ? null : r.Value,
                HasValue = !string.IsNullOrEmpty(r.Value),
                Source = r.Source.ToString(),
                IsOverridden = r.Source == PluginSettingsStore.PluginSettingSource.Project
                    ? projectId is not null
                    : r.Source == PluginSettingsStore.PluginSettingSource.System && projectId is null,
            })
            .ToList();

        return Ok(new PluginSettingsDto { PluginName = plugin.Name, Fields = fields });
    }

    private async Task<IActionResult> WriteAsync(
        string name, long? projectId, SetPluginSettingsDto dto, CancellationToken ct)
    {
        var plugin = PluginCatalog.FindByName(name);
        if (plugin is null)
        {
            return NotFound();
        }

        var schema = plugin.Settings ?? new PluginSettingsSchema();
        var rejected = await _store.WriteAsync(
            plugin.Name, schema, projectId, dto.Values, CurrentUser, ct);

        if (rejected.Count > 0)
        {
            // Reported rather than ignored: a key the schema does not declare at this scope can
            // never be read back or rendered, so silently accepting it would look like a save that
            // worked and changed nothing.
            // The rejected keys ride as a ProblemDetails extension: a client that only knows the
            // base shape still reads the message, one that knows about "keys" can highlight them.
            return Invalid(
                "These keys are not declared by the plugin at this scope.",
                new Dictionary<string, object?> { ["keys"] = rejected });
        }

        return await ReadAsync(name, projectId, ct);
    }
}
