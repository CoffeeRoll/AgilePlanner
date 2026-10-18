using System.Collections.Generic;

namespace AgilePlanner.Dtos.Plugins
{
    /// <summary>
    /// Where one plugin's translations are, for the web client to load into the plugin's own
    /// namespace (AgilePlanner.Plugins/Specs/Internationalization.md 2.1).
    /// </summary>
    public class PluginTranslationsDto
    {
        /// <summary>
        /// The plugin's package id, such as <c>AgilePlanner.Plugins.Triage</c>: the namespace its
        /// sentences are looked up in, and what its error codes start with.
        /// </summary>
        public string Package { get; set; } = string.Empty;

        /// <summary>
        /// Each locale the plugin ships, and the URL of its catalog. The URL carries a hash of the
        /// file, so it can be cached for good and a changed file is a new URL.
        /// </summary>
        public Dictionary<string, string> Locales { get; set; } = new();
    }
}
