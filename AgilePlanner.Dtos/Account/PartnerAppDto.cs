using System.Collections.Generic;

namespace AgilePlanner.Dtos.Account
{
    /// <summary>
    /// One entry in the partner-apps menu (AP-25).
    /// </summary>
    /// <remarks>
    /// An entry points at a partner app in one of two ways, and never both. A LITERAL url, for
    /// anything the deployment knows nothing about, or a PROVIDER key, where the url is resolved
    /// from the deployment's own configuration at read time. The second exists because the chart
    /// already configures the public addresses of the companions it deploys: asking an
    /// administrator to retype one is asking them to maintain a copy that goes stale the next time
    /// a hostname changes.
    /// </remarks>
    public class PartnerAppDto
    {
        public string Label { get; set; } = string.Empty;

        /// <summary>
        /// Where the entry goes. For a provider entry this is resolved from configuration, so it
        /// is null when the deployment no longer configures that provider.
        /// </summary>
        public string? Url { get; set; }

        /// <summary>
        /// The deployment provider this entry follows, or null for a literal url.
        /// </summary>
        public string? Provider { get; set; }

        /// <summary>
        /// Off hides the entry without deleting it, so a temporarily retired app can come back
        /// without being retyped.
        /// </summary>
        public bool Enabled { get; set; }

        /// <summary>
        /// Whether this entry currently has somewhere to go. False for a provider the deployment
        /// stopped configuring.
        /// </summary>
        /// <remarks>
        /// Sent so the administration list can say WHY an entry is missing from the menu. Readers
        /// never receive an unresolved entry at all, because a menu item that goes nowhere is
        /// worse than one that is absent.
        /// </remarks>
        public bool Resolved { get; set; }

        /// <summary>
        /// One sentence for an administrator when the entry cannot be shown.
        /// </summary>
        public string? Detail { get; set; }

        /// <summary>
        /// The same sentence with its code and arguments, so the web client can write it in the
        /// reader's language. Added beside the English rather than in place of it: the DTOs are
        /// part of the plugin contract, where a member changing type is a breaking change.
        /// </summary>
        public MessageDto? DetailCoded { get; set; }
    }

    /// <summary>
    /// The write shape for one entry. Url and Provider are alternatives; exactly one is required.
    /// </summary>
    public class SavePartnerAppDto
    {
        public required string Label { get; set; }

        public string? Url { get; set; }

        public string? Provider { get; set; }

        public bool Enabled { get; set; } = true;
    }

    /// <summary>
    /// The whole menu, in the order it should appear.
    /// </summary>
    /// <remarks>
    /// The entire list rather than one entry at a time, because it is stored as a single settings
    /// value and its order is the order of the array. There is nothing to address an individual
    /// entry by, and inventing ids to support partial writes would be inventing them for that
    /// alone.
    /// </remarks>
    public class SavePartnerAppsDto
    {
        public required List<SavePartnerAppDto> Apps { get; set; }
    }

    /// <summary>
    /// What an administrator can choose from: the entries as stored, and the deployment providers
    /// available to point at.
    /// </summary>
    public class PartnerAppsAdminDto
    {
        public List<PartnerAppDto> Apps { get; set; } = new();

        /// <summary>
        /// Provider keys this deployment configures a public url for, so the editor can offer them
        /// rather than asking somebody to know their names.
        /// </summary>
        public List<string> AvailableProviders { get; set; } = new();
    }
}
