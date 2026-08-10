using AgilePlanner.PluginSdk;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>Mints a settings accessor bound to one plugin's identity.</summary>
public sealed class PluginSettingsFactory(PluginSettingsStore _store) : IPluginSettingsFactory
{
    public IPluginSettings For(PluginIdentity identity) => new PluginSettingsService(identity, _store);
}

/// <summary>
/// One plugin's view of its own settings.
///
/// <para>
/// The identity is supplied by the host, and the schema is looked up from the catalog by that
/// identity - so a plugin reads its own declared keys and nothing else. The isolation is not a
/// check that could be forgotten; there is simply no way to name another plugin.
/// </para>
/// </summary>
public sealed class PluginSettingsService(PluginIdentity _identity, PluginSettingsStore _store)
    : IPluginSettings
{
    /// <summary>
    /// The plugin's declared schema, or an empty one if it declares nothing.
    ///
    /// Read per call rather than captured: this accessor is scoped to a request, and resolution has
    /// to reflect what is stored NOW. A setting changed in the UI taking effect on the next request
    /// is the whole reason this exists instead of IOptions.
    /// </summary>
    private PluginSettingsSchema Schema =>
        PluginCatalog.FindByName(_identity.Name)?.Settings ?? new PluginSettingsSchema();

    public async Task<string?> GetAsync(
        string key, long? projectId = null, CancellationToken ct = default)
    {
        var resolved = await _store.ResolveAsync(_identity.Name, Schema, projectId, ct);
        return resolved.FirstOrDefault(r => r.Field.Key == key)?.Value;
    }

    public async Task<IReadOnlyDictionary<string, string?>> GetAllAsync(
        long? projectId = null, CancellationToken ct = default)
    {
        var resolved = await _store.ResolveAsync(_identity.Name, Schema, projectId, ct);
        return resolved.ToDictionary(r => r.Field.Key, r => r.Value);
    }
}
