namespace AgilePlanner.Dtos.Account
{
    /// <summary>
    /// A plugin's frontend bundle, as the app needs it to load one at runtime
    /// (Specs/FrontendPlugins.md). Mostly a pass-through of the plugin.json its build generated:
    /// the server's job is to say which plugins are installed and enabled, not to describe them.
    /// </summary>
    public class FrontendPluginDto
    {
        /// <summary>The plugin's id, lowercased — what the host scopes its state and settings by.</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Absolute URL of the bundle to import. Built from the plugin's directory, so a
        /// plugin dropped into the volume is reachable without any routing change.</summary>
        public string Entry { get; set; } = string.Empty;

        /// <summary>Subresource integrity of the entry, straight from the manifest, so the client
        /// can refuse a bundle that is not the one the plugin's build produced.</summary>
        public string Integrity { get; set; } = string.Empty;

        /// <summary>The SDK major range the plugin was built against, e.g. "^1". The app checks
        /// this before importing: a plugin built for an SDK the app no longer speaks should be
        /// skipped with a clear message, not fail somewhere inside its own render.</summary>
        public string Sdk { get; set; } = string.Empty;

        /// <summary>The plugin's own version, for display and support.</summary>
        public string Version { get; set; } = string.Empty;
    }
}
