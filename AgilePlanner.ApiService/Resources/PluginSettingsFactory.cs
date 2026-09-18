using AgilePlanner.PluginSdk;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Mints a settings accessor bound to one plugin's identity.
/// </summary>
public sealed class PluginSettingsFactory(PluginSettingsStore _store) : IPluginSettingsFactory
{
    public IPluginSettings For(PluginIdentity identity) => new PluginSettingsService(identity, _store);
}
