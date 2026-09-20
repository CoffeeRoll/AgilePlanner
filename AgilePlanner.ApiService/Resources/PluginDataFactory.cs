using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Mints per-plugin data accessors. Registered once by the host; the SDK's
/// <c>AddPluginData&lt;TPlugin&gt;</c> resolves it and binds the plugin's identity.
/// </summary>
public sealed class PluginDataFactory(PluginDataDependencies _deps) : IPluginDataFactory
{
    public IPluginData For(PluginIdentity identity) => new PluginDataService(identity, _deps);
}
