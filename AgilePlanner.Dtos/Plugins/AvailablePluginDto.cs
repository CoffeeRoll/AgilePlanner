using System.Collections.Generic;

namespace AgilePlanner.Dtos.Plugins
{
    /// <summary>
    /// One configured catalog and whether it could be read.
    /// </summary>
    /// <remarks>
    /// Reported even when it fails. A catalog silently dropped shows fewer plugins, which is
    /// indistinguishable from a plugin having been withdrawn and sends an administrator looking in
    /// the wrong place entirely (Specs/PluginInstallation.md).
    /// </remarks>
    public class PluginCatalogSourceDto
    {
        public string Url { get; set; } = string.Empty;
        public string? Name { get; set; }
        public string? Publisher { get; set; }
        public bool Read { get; set; }

        /// <summary>
        /// Configured by the deployment rather than added here, so it cannot be removed
        /// from this page - the operator's baseline.
        /// </summary>
        public bool Locked { get; set; }

        /// <summary>
        /// Why it could not be read. Shown so the administrator can fix it rather than
        /// guess; the UI pairs this with a retry.
        /// </summary>
        public string? Error { get; set; }
    }

    /// <summary>
    /// One version of a plugin, as the install confirmation needs to describe it.
    /// </summary>
    public class PluginVersionDto
    {
        public string Version { get; set; } = string.Empty;

        /// <summary>
        /// The plugin SDK range it was built against, e.g. "^1".
        /// </summary>
        public string Sdk { get; set; } = string.Empty;

        /// <summary>
        /// Decided by the SERVER, which knows its own SDK version. The browser
        /// re-deriving this would be a second copy of one rule, and the copy that drifts
        /// unnoticed.
        /// </summary>
        public bool Compatible { get; set; }

        /// <summary>
        /// Why not, when it is not. Incompatible versions are shown rather than hidden,
        /// so this is what the UI puts beside them.
        /// </summary>
        public string? IncompatibleReason { get; set; }

        /// <summary>
        /// The same sentence with its code and arguments, so the web client can write it in the
        /// reader's language. Added beside the English rather than in place of it: the DTOs are
        /// part of the plugin contract, where a member changing type is a breaking change.
        /// </summary>
        public MessageDto? IncompatibleReasonCoded { get; set; }

        /// <summary>
        /// SPDX expression. Stated in the confirmation, because installing is accepting
        /// it and nobody can accept what they were not shown.
        /// </summary>
        public string? License { get; set; }
        public string? LicenseUrl { get; set; }

        public bool HasFrontend { get; set; }

        /// <summary>
        /// Whether it owns database tables, and so runs migrations on first start.
        /// </summary>
        public bool OwnsTables { get; set; }

        public bool Deprecated { get; set; }

        // ---- what it will be able to do, shown BEFORE installing ----

        public List<string> RequiredCapabilities { get; set; } = new();
        public List<string> OptionalCapabilities { get; set; } = new();

        /// <summary>
        /// Whether it asks to act with no user present - the one that deserves its own
        /// line in the confirmation.
        /// </summary>
        public bool RequiresSystemActor { get; set; }

        public string? CapabilityRationale { get; set; }
    }

    /// <summary>
    /// A plugin a catalog offers, merged with what is installed.
    /// </summary>
    public class AvailablePluginDto
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
        public string? Source { get; set; }

        /// <summary>
        /// Which catalog offered it. Trust attaches to a catalog, so this is shown.
        /// </summary>
        public string CatalogName { get; set; } = string.Empty;
        public string? Publisher { get; set; }

        public bool Installed { get; set; }
        public string? InstalledVersion { get; set; }
        public bool UpdateAvailable { get; set; }

        /// <summary>
        /// What an install defaults to - the newest USABLE version, not the newest.
        /// </summary>
        public string? LatestCompatibleVersion { get; set; }

        /// <summary>
        /// Every version, newest first, including incompatible ones.
        /// </summary>
        public List<PluginVersionDto> Versions { get; set; } = new();
    }

    /// <summary>
    /// The Available section: what the catalogs offer, and the state of the catalogs.
    /// </summary>
    public class AvailablePluginsDto
    {
        public List<PluginCatalogSourceDto> Sources { get; set; } = new();
        public List<AvailablePluginDto> Plugins { get; set; } = new();

        /// <summary>
        /// Package ids present on disk that produced no loaded plugin: installed and
        /// awaiting a restart, or installed and failing to load. Drives the banner.
        /// </summary>
        public List<string> PendingRestart { get; set; } = new();

        /// <summary>
        /// Whether this deployment supervises the API process, and so whether restarting
        /// it from here would bring it back. False means the button is not offered at all.
        /// </summary>
        public bool CanRestart { get; set; }
    }
}
