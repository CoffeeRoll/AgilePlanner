namespace AgilePlanner.PluginSdk;

/// <summary>
/// Host-implemented view of the plugin enable/disable switches (system settings + per-project
/// overrides). Pass any plugin-provided service instance (including <c>this</c> from a plugin's own
/// controller) — the host maps its assembly back to the owning plugin. Host (built-in) services are
/// always enabled.
/// </summary>
public interface IPluginGate
{
    bool IsEnabledForProject(object service, long projectId);
}
