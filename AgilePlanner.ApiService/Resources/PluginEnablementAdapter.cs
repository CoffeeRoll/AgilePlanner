namespace AgilePlanner.ApiService.Resources;

public sealed class PluginEnablementAdapter(PluginGate _gate) : IPluginEnablement
{
    public bool IsEnabledForProject(string pluginName, long projectId)
        => _gate.IsPluginEnabledForProject(pluginName, projectId);
}
