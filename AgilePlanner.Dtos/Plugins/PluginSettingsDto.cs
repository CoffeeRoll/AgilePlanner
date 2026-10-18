using System.Collections.Generic;

namespace AgilePlanner.Dtos.Plugins
{
    /// <summary>
    /// One configurable field, with its declaration and its current effective value, for the
    /// generic settings form core renders (Specs/FrontendPlugins.md).
    /// </summary>
    public class PluginSettingFieldDto
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;

        /// <summary>
        /// "Text", "Secret", "Url", "Number", "Bool" or "Select".
        /// </summary>
        public string Kind { get; set; } = "Text";

        /// <summary>
        /// "System" or "Project".
        /// </summary>
        public string Scope { get; set; } = "System";

        public bool Required { get; set; }
        public string? Help { get; set; }
        public List<string> Options { get; set; } = new();

        /// <summary>
        /// The effective value - EXCEPT for secrets, which are always null. A secret that has been
        /// set is advertised by <see cref="HasValue"/> alone, so the form can show a filled
        /// placeholder without the value ever leaving the server.
        /// </summary>
        public string? Value { get; set; }

        /// <summary>
        /// Whether anything supplies a value. The only signal a client gets about a
        /// secret's presence.
        /// </summary>
        public bool HasValue { get; set; }

        /// <summary>
        /// Where the effective value came from: "Unset", "Default", "Configuration", "System" or
        /// "Project". This is what lets the form say "inherited from deployment configuration"
        /// rather than showing a value that looks editable but is not stored anywhere.
        /// </summary>
        public string Source { get; set; } = "Unset";

        /// <summary>
        /// Whether a stored row exists at THIS scope, and therefore whether Reset does
        /// anything. Distinct from HasValue, which is true for an inherited value too.
        /// </summary>
        public bool IsOverridden { get; set; }
    }

    /// <summary>
    /// A plugin's settings for one scope.
    /// </summary>
    public class PluginSettingsDto
    {
        public string PluginName { get; set; } = string.Empty;

        /// <summary>
        /// The plugin's package id, whose catalog has its fields' labels in the reader's language,
        /// under <c>settings.&lt;field&gt;</c> (<see cref="PluginTranslationsDto"/>).
        /// </summary>
        public string Package { get; set; } = string.Empty;

        public List<PluginSettingFieldDto> Fields { get; set; } = new();
    }

    /// <summary>
    /// Values to store. A key that is absent is left alone, and a key whose value is null is left
    /// alone too - which is how a form can be submitted without echoing back a secret it never
    /// received. Clearing a value is DELETE (reset to inherited), not an empty string.
    /// </summary>
    public class SetPluginSettingsDto
    {
        public Dictionary<string, string?> Values { get; set; } = new();
    }
}
