using System.Collections.Generic;

namespace AgilePlanner.Dtos.Account
{
    /// <summary>A dynamically loaded plugin and its enablement, for the System settings page.</summary>
    public class PluginStateDto
    {
        public string Name { get; set; } = string.Empty;
        public string AssemblyName { get; set; } = string.Empty;
        public bool Enabled { get; set; }

        /// <summary>Resource-provider keys the plugin contributes (e.g. "gitea").</summary>
        public List<string> ProviderKeys { get; set; } = new();
    }

    public class SetPluginEnabledDto
    {
        public bool Enabled { get; set; }
    }
}
