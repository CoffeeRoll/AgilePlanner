using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using AgilePlanner.PluginSdk;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Reads and writes plugin settings, and is the only place that knows how a value is resolved or
/// how a secret is stored (Specs/FrontendPlugins.md, "Plugin settings").
/// </summary>
public sealed class PluginSettingsStore(
    ApplicationDbContext _db,
    IConfiguration _configuration,
    IDataProtectionProvider _dataProtection,
    ILogger<PluginSettingsStore> _logger)
{
    /// <summary>
    /// The purpose string secrets are encrypted under. Changing it makes every stored secret
    /// unreadable, so it is a constant rather than anything derived.
    /// </summary>
    private const string ProtectorPurpose = "AgilePlanner.PluginSettings";

    private IDataProtector Protector => _dataProtection.CreateProtector(ProtectorPurpose);

    /// <summary>
    /// What a caller may do with one field: its declaration and where its value came from.
    /// </summary>
    public sealed record ResolvedSetting(
        PluginSettingField Field, string? Value, PluginSettingSource Source);

    public enum PluginSettingSource
    {
        /// <summary>
        /// Nothing supplies a value.
        /// </summary>
        Unset,
        /// <summary>
        /// The plugin's declared default.
        /// </summary>
        Default,
        /// <summary>
        /// Deployment configuration - environment variables, appsettings.
        /// </summary>
        Configuration,
        /// <summary>
        /// A stored system-scope row.
        /// </summary>
        System,
        /// <summary>
        /// A stored row for this project.
        /// </summary>
        Project,
    }

    /// <summary>
    /// Every field in the schema with its effective value, for one scope.
    ///
    /// <para>
    /// Resolution runs project row -> system row -> deployment configuration -> declared default.
    /// Deployment configuration sits UNDER the stored values on purpose: existing installs
    /// configure through environment variables and must keep working, but if environment won an
    /// admin would change a value in the UI and watch nothing happen - the UI would be a lie.
    /// </para>
    /// </summary>
    public async Task<IReadOnlyList<ResolvedSetting>> ResolveAsync(
        string pluginName, PluginSettingsSchema schema, long? projectId, CancellationToken ct)
    {
        var rows = await RowsAsync(pluginName, projectId, ct);
        // Only the fields this scope can actually hold a value for.
        //
        // A Project-scoped field asked for at system level (projectId null) could resolve from
        // nothing: not from a project row, because there is no project; not from a system row,
        // because SetAsync refuses to write one at the wrong scope. It rendered as a permanently
        // empty box that rejected anything typed into it, which read as "this setting does nothing"
        // rather than "this setting belongs on a project".
        var wanted = projectId is null ? PluginSettingScope.System : PluginSettingScope.Project;

        var resolved = new List<ResolvedSetting>();
        foreach (var field in schema.Fields)
        {
            if (field.Scope != wanted)
            {
                continue;
            }

            // A project-scope field has no system value to fall back to and vice versa, so only
            // rows matching the field's declared scope are considered.
            PluginSetting? project = field.Scope == PluginSettingScope.Project && projectId is not null
                ? rows.FirstOrDefault(r => r.ProjectId == projectId && r.Key == field.Key)
                : null;
            var system = field.Scope == PluginSettingScope.System
                ? rows.FirstOrDefault(r => r.ProjectId == null && r.Key == field.Key)
                : null;

            if (project is not null)
            {
                resolved.Add(new(field, Read(project), PluginSettingSource.Project));
            }
            else if (system is not null)
            {
                resolved.Add(new(field, Read(system), PluginSettingSource.System));
            }
            else if (field.ConfigurationKey is { Length: > 0 } key &&
                     _configuration[key] is { Length: > 0 } fromConfig)
            {
                resolved.Add(new(field, fromConfig, PluginSettingSource.Configuration));
            }
            else if (field.Default is { Length: > 0 })
            {
                resolved.Add(new(field, field.Default, PluginSettingSource.Default));
            }
            else
            {
                resolved.Add(new(field, null, PluginSettingSource.Unset));
            }
        }

        return resolved;
    }

    /// <summary>
    /// Stores values for one scope. Keys not in <paramref name="values"/> are left alone, so a form
    /// can submit only what changed - and, critically, so a secret the client never received can be
    /// left untouched by omission rather than blanked.
    /// </summary>
    /// <returns>Keys that were rejected because the schema does not declare them at this scope.</returns>
    public async Task<IReadOnlyList<string>> WriteAsync(
        string pluginName,
        PluginSettingsSchema schema,
        long? projectId,
        IReadOnlyDictionary<string, string?> values,
        string actor,
        CancellationToken ct)
    {
        var scope = projectId is null ? PluginSettingScope.System : PluginSettingScope.Project;
        var rows = await RowsAsync(pluginName, projectId, ct);
        var rejected = new List<string>();

        foreach (var (key, value) in values)
        {
            var field = schema.Fields.FirstOrDefault(
                f => f.Key == key && f.Scope == scope);
            if (field is null)
            {
                // A key the plugin never declared, or declared at the other scope. Refused rather
                // than stored: an undeclared row is invisible in the UI and unreadable by the
                // plugin, so accepting it would silently do nothing.
                rejected.Add(key);
                continue;
            }

            var existing = rows.FirstOrDefault(r => r.Key == key && r.ProjectId == projectId);

            // Null means "leave it alone" - how a form submits without echoing back a secret it
            // was never given. Clearing a value is DELETE, which returns it to inheriting.
            if (value is null)
            {
                continue;
            }

            var stored = field.Kind == PluginSettingKind.Secret ? Protector.Protect(value) : value;

            if (existing is null)
            {
                _db.PluginSettings.Add(new PluginSetting
                {
                    PluginName = pluginName,
                    ProjectId = projectId,
                    Key = key,
                    Value = stored,
                    IsSecret = field.Kind == PluginSettingKind.Secret,
                    UpdatedAt = DateTime.UtcNow,
                    UpdatedByName = actor,
                });
            }
            else
            {
                existing.Value = stored;
                existing.IsSecret = field.Kind == PluginSettingKind.Secret;
                existing.UpdatedAt = DateTime.UtcNow;
                existing.UpdatedByName = actor;
            }
        }

        await _db.SaveChangesAsync(ct);
        return rejected;
    }

    /// <summary>
    /// Deletes a stored value, returning the setting to whatever it inherits - a system row, then
    /// deployment configuration, then the default. This is "Reset", and it is a different operation
    /// from setting it to empty, which would mean "deliberately blank".
    /// </summary>
    public async Task<bool> ResetAsync(
        string pluginName, long? projectId, string key, CancellationToken ct)
    {
        var row = await _db.PluginSettings.FirstOrDefaultAsync(
            s => s.PluginName == pluginName && s.ProjectId == projectId && s.Key == key, ct);
        if (row is null)
        {
            return false;
        }

        _db.PluginSettings.Remove(row);
        await _db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>
    /// The rows that could apply to this scope: the project's own, plus the system-wide ones a
    /// project-scope read falls back to. One query rather than two, because every caller needs both.
    /// </summary>
    private Task<List<PluginSetting>> RowsAsync(string pluginName, long? projectId, CancellationToken ct) =>
        _db.PluginSettings
            .Where(s => s.PluginName == pluginName && (s.ProjectId == null || s.ProjectId == projectId))
            .ToListAsync(ct);

    /// <summary>
    /// The plaintext of a row. Decryption failure is logged and treated as unset rather than
    /// thrown: the realistic cause is a keyring that did not survive a deployment, and one
    /// unreadable credential should degrade that plugin, not take down every settings page and
    /// every request that reads any setting.
    /// </summary>
    private string? Read(PluginSetting row)
    {
        if (!row.IsSecret)
        {
            return row.Value;
        }

        try
        {
            return Protector.Unprotect(row.Value);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Could not decrypt {Plugin} setting '{Key}'. The Data Protection keyring has " +
                "probably changed; the value must be entered again.", row.PluginName, row.Key);
            return null;
        }
    }
}
