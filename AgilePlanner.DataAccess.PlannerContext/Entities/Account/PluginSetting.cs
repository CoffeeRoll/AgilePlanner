using System;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Account;

/// <summary>
/// One configured value for one plugin, at system or project scope (Specs/FrontendPlugins.md).
///
/// <para>
/// A table of its own rather than more keys in <see cref="SystemSetting"/>, which holds
/// <c>plugin:&lt;Name&gt;:enabled</c> and capability grants. Those are system-wide by nature;
/// these have a project dimension, and encoding a project id into a string key would make every
/// per-project read a prefix scan and every uniqueness guarantee a convention.
/// </para>
/// </summary>
public class PluginSetting
{
    public long Id { get; set; }

    /// <summary>
    /// The plugin's <c>IAgilePlannerPlugin.Name</c> - the same string the enable switch
    /// and capability grants key on.
    /// </summary>
    public string PluginName { get; set; } = string.Empty;

    /// <summary>
    /// The project this value applies to, or null for the system-wide value. Null is
    /// what makes the two scopes one table: resolution reads the project row, then this one.
    /// </summary>
    public long? ProjectId { get; set; }

    /// <summary>
    /// Matches a <c>PluginSettingField.Key</c> in the plugin's declared schema. A row
    /// whose key is no longer declared is ignored on read rather than deleted, so downgrading a
    /// plugin does not discard its configuration.
    /// </summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>
    /// The stored value. Ciphertext when <see cref="IsSecret"/> - see PluginSettingsStore,
    /// which is the only thing that should read this property directly.
    /// </summary>
    public string Value { get; set; } = string.Empty;

    /// <summary>
    /// Whether <see cref="Value"/> is encrypted, recorded per row rather than looked up from the
    /// schema at read time. A plugin that changes a field from Secret to Text (or is uninstalled
    /// while rows remain) must not turn its stored ciphertext into a value shown to an admin.
    /// </summary>
    public bool IsSecret { get; set; }

    public DateTime UpdatedAt { get; set; }
    public string UpdatedByName { get; set; } = string.Empty;
}
