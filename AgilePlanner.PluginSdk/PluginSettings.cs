using Microsoft.Extensions.DependencyInjection;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// What kind of value a setting holds. Deliberately small (Specs/FrontendPlugins.md): it exists so
/// core can render an input and validate what comes back, not to be a form language. A plugin that
/// genuinely needs a richer editor contributes a settings panel from its frontend instead.
/// </summary>
public enum PluginSettingKind
{
    Text,
    /// <summary>
    /// Never returned to a client and encrypted at rest.
    /// </summary>
    Secret,
    Url,
    Number,
    Bool,
    /// <summary>
    /// One of <see cref="PluginSettingField.Options"/>.
    /// </summary>
    Select,
}

/// <summary>
/// Where a setting is held, and therefore who may change it.
/// </summary>
public enum PluginSettingScope
{
    /// <summary>
    /// One value for the whole instance. System admins only.
    /// </summary>
    System,
    /// <summary>
    /// Set per project by that project's admins.
    /// </summary>
    Project,
}

/// <summary>
/// One configurable value a plugin declares.
/// </summary>
/// <param name="Key">Stable identifier, used in storage and in <see cref="IPluginSettings"/>.</param>
/// <param name="Label">What an administrator sees.</param>
/// <param name="Kind">How to render and validate it.</param>
/// <param name="Scope">System-wide, or per project.</param>
/// <param name="Required">Whether the plugin can work without it.</param>
/// <param name="Help">One line under the field.</param>
/// <param name="Default">Used when nothing is stored and deployment configuration is silent.</param>
/// <param name="Options">Allowed values, for <see cref="PluginSettingKind.Select"/>.</param>
/// <param name="ConfigurationKey">
/// The deployment-configuration key this setting falls back to, e.g.
/// <c>ResourceProviders:Gitea:BaseUrl</c>. This is what lets settings arrive without breaking
/// existing installs: everything configured through environment variables keeps working, and a
/// stored value simply takes precedence. Null means the setting has no deployment equivalent.
/// </param>
public sealed record PluginSettingField(
    string Key,
    string Label,
    PluginSettingKind Kind = PluginSettingKind.Text,
    PluginSettingScope Scope = PluginSettingScope.System,
    bool Required = false,
    string? Help = null,
    string? Default = null,
    IReadOnlyList<string>? Options = null,
    string? ConfigurationKey = null);

/// <summary>
/// Everything a plugin can be configured with.
/// </summary>
public sealed class PluginSettingsSchema
{
    public IReadOnlyList<PluginSettingField> Fields { get; init; } = [];
}

/// <summary>
/// Implemented by a plugin that has settings. Declared rather than coded, for the same reason
/// capabilities are: core renders the form, so a plugin installed from a market - or one with no
/// frontend at all, as Triage is today - can still be configured.
/// </summary>
public interface IPluginSettingsDeclaration
{
    PluginSettingsSchema Settings { get; }
}

/// <summary>
/// Reads the calling plugin's settings, resolved for a request.
///
/// <para>
/// Not <c>IOptions&lt;T&gt;</c>, and it cannot be: <c>IOptions</c> binds once at startup, and the
/// entire point of settings over environment variables is that changing one takes effect on the
/// next request rather than the next restart.
/// </para>
///
/// <para>
/// Scoped to the plugin that asks, by the same identity machinery <see cref="IPluginData"/> uses,
/// so one plugin cannot read another's credentials.
/// </para>
/// </summary>
public interface IPluginSettings
{
    /// <summary>
    /// The effective value of a key, or null when nothing supplies one.
    ///
    /// Resolution order: this project's stored value, then the system-wide stored value, then
    /// deployment configuration (the field's <see cref="PluginSettingField.ConfigurationKey"/>),
    /// then the field's default.
    /// </summary>
    /// <param name="projectId">The project in scope, or null to resolve system scope only.</param>
    Task<string?> GetAsync(string key, long? projectId = null, CancellationToken ct = default);

    /// <summary>
    /// Every declared key, resolved as <see cref="GetAsync"/> does. Includes secrets in the clear -
    /// this is the plugin's own configuration, on the server, which is the one place they are
    /// legitimately readable.
    /// </summary>
    Task<IReadOnlyDictionary<string, string?>> GetAllAsync(
        long? projectId = null, CancellationToken ct = default);
}

/// <summary>
/// Settings for one plugin, as a type-distinct DI registration.
/// </summary>
/// <typeparam name="TPlugin">The plugin these belong to.</typeparam>
public interface IPluginSettings<TPlugin> : IPluginSettings where TPlugin : IAgilePlannerPlugin;

/// <summary>
/// Host-implemented; mints a settings accessor bound to one plugin's identity.
/// </summary>
public interface IPluginSettingsFactory
{
    IPluginSettings For(PluginIdentity identity);
}

/// <summary>
/// Registration helper a plugin calls from its <see cref="PluginSetupContext"/>.
/// </summary>
public static class PluginSettingsRegistration
{
    /// <summary>
    /// Registers <see cref="IPluginSettings{TPlugin}"/> bound to this plugin's host-issued
    /// identity. Call from <see cref="IAgilePlannerPluginWithContext.ConfigureServices"/>:
    /// <code>context.Services.AddPluginSettings&lt;MyPlugin&gt;(context.Identity);</code>
    ///
    /// <para>
    /// The identity comes from the host rather than from the plugin naming itself, for the same
    /// reason it does for data access: a plugin that could name any plugin could read any
    /// plugin's credentials.
    /// </para>
    /// </summary>
    public static IServiceCollection AddPluginSettings<TPlugin>(
        this IServiceCollection services, PluginIdentity identity)
        where TPlugin : IAgilePlannerPlugin
    {
        services.AddScoped<IPluginSettings<TPlugin>>(sp =>
            new PluginSettingsHandle<TPlugin>(
                sp.GetRequiredService<IPluginSettingsFactory>().For(identity)));
        return services;
    }
}

/// <summary>
/// Type-distinct wrapper so each plugin's accessor is its own DI registration.
/// </summary>
internal sealed class PluginSettingsHandle<TPlugin>(IPluginSettings _inner) : IPluginSettings<TPlugin>
    where TPlugin : IAgilePlannerPlugin
{
    public Task<string?> GetAsync(string key, long? projectId = null, CancellationToken ct = default) =>
        _inner.GetAsync(key, projectId, ct);

    public Task<IReadOnlyDictionary<string, string?>> GetAllAsync(
        long? projectId = null, CancellationToken ct = default) =>
        _inner.GetAllAsync(projectId, ct);
}
