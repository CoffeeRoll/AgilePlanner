using System.Collections.Generic;

namespace AgilePlanner.Dtos.Plugins
{
    /// <summary>
    /// A dynamically loaded plugin and its enablement, for the System settings page.
    /// </summary>
    public class PluginStateDto
    {
        public string Name { get; set; } = string.Empty;
        public string AssemblyName { get; set; } = string.Empty;
        public bool Enabled { get; set; }

        /// <summary>
        /// The version of the assembly currently LOADED, or null when it carries none.
        /// </summary>
        /// <remarks>
        /// Read from the loaded assembly rather than from the catalog, so it says what is running
        /// rather than what is on offer. After an update those differ until the API restarts, and
        /// the running one is what a reader of this list needs.
        /// </remarks>
        public string? Version { get; set; }

        /// <summary>
        /// Resource-provider keys the plugin contributes.
        /// </summary>
        public List<string> ProviderKeys { get; set; } = new();

        // ---- core data access (Specs/PluginDataAccess.md) ----

        /// <summary>
        /// Capabilities the plugin says it cannot work without.
        /// </summary>
        public List<string> RequiredCapabilities { get; set; } = new();

        /// <summary>
        /// Capabilities it uses when available and degrades without.
        /// </summary>
        public List<string> OptionalCapabilities { get; set; } = new();

        /// <summary>
        /// Whether it asks to act with no user present. Declaring this grants nothing -
        /// each project opts in separately.
        /// </summary>
        public bool RequiresSystemActor { get; set; }

        /// <summary>
        /// Why the plugin says it needs these, shown at approval time.
        /// </summary>
        public string? CapabilityRationale { get; set; }

        /// <summary>
        /// Capabilities the plugin can currently use - whether an admin approved them or
        /// they came from installing it (see <see cref="AutoGranted"/>).
        /// </summary>
        public List<string> GrantedCapabilities { get; set; } = new();

        /// <summary>
        /// True when nobody has reviewed this plugin yet, so what it holds came from being
        /// installed rather than from a decision. Approving (or revoking) once clears this.
        /// </summary>
        public bool AutoGranted { get; set; }

        /// <summary>
        /// Requested capabilities that are never granted on install and always need an
        /// explicit yes. Sent from the server so the policy lives in one place and the UI can say
        /// WHY a required capability is still off.
        /// </summary>
        public List<string> CapabilitiesNeedingApproval { get; set; } = new();

        /// <summary>
        /// True when the plugin's request has changed since it was last approved. What it
        /// already had keeps working; the newly-requested capabilities are denied until approved.
        /// </summary>
        public bool NeedsReapproval { get; set; }
    }

    public class SetPluginEnabledDto
    {
        public bool Enabled { get; set; }
    }

    /// <summary>
    /// A system admin approving what a plugin may do with core data.
    /// </summary>
    public class SetPluginGrantsDto
    {
        public List<string> Capabilities { get; set; } = new();
    }
}
