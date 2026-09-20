using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// One system-enabled plugin's availability for a specific project.
    /// </summary>
    public class ProjectPluginDto
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// False when this project turned the plugin off in project settings.
        /// </summary>
        public bool Enabled { get; set; }

        // ---- core data access (Specs/PluginDataAccess.md) ----

        /// <summary>
        /// Capabilities available to this project (system-approved, minus anything this
        /// project withheld).
        /// </summary>
        public List<string> EffectiveCapabilities { get; set; } = new();

        /// <summary>
        /// Capabilities this project has withheld from the plugin.
        /// </summary>
        public List<string> WithheldCapabilities { get; set; } = new();

        /// <summary>
        /// Whether the plugin asks to act without a user. When false there is nothing to
        /// decide and the toggle is not shown.
        /// </summary>
        public bool RequiresSystemActor { get; set; }

        /// <summary>
        /// Whether THIS project lets the plugin act without a user. Default false - it is
        /// an affirmative, per-project decision (Specs/PluginDataAccess.md D1).
        /// </summary>
        public bool SystemActorAllowed { get; set; }
    }

    /// <summary>
    /// A project admin adjusting what a plugin may do in their project.
    /// </summary>
    public class SetProjectPluginSettingsDto
    {
        /// <summary>
        /// Capabilities to withhold from the plugin here. Can only narrow what the system
        /// granted, never widen it.
        /// </summary>
        public List<string> WithheldCapabilities { get; set; } = new();

        /// <summary>
        /// Whether the plugin may act in this project with no user present.
        /// </summary>
        public bool SystemActorAllowed { get; set; }
    }
}
