using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// SDK-visible view of <see cref="PluginGate"/> for plugin-side gating (e.g. a plugin's
/// own Run endpoint honoring its enable/disable switch).
/// </summary>
public sealed class PluginGateAdapter(PluginGate _gate) : IPluginGate
{
    public bool IsEnabledForProject(object service, long projectId)
        => _gate.IsEnabledForProject(service, projectId);
}
