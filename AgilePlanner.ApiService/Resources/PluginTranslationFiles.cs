using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// The translation catalogs a plugin ships: <c>locales/&lt;locale&gt;.json</c> at its package's root
/// (AgilePlanner.Plugins/Specs/Internationalization.md 2.1).
/// </summary>
/// <remarks>
/// Beside the assembly rather than in <c>web/</c>, so a plugin with no frontend - Triage, whose card
/// fields the host draws - ships its catalog exactly as the others do. The web client loads each one
/// into a namespace named after the plugin's package id.
/// </remarks>
public static partial class PluginTranslationFiles
{
    /// <summary>
    /// A locale as a file name can carry it: <c>en-US</c>, <c>zh-Hant-TW</c>. No dot and no separator,
    /// so a file named anything else is not a catalog, whatever it holds.
    /// </summary>
    [GeneratedRegex("^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})*$")]
    private static partial Regex LocaleShape();

    public static bool IsLocale(string value) => LocaleShape().IsMatch(value);

    public static string LocalesDirectory(LoadedPlugin plugin) => Path.Combine(plugin.Directory, "locales");

    /// <summary>
    /// Each locale the plugin ships, and the file holding it. Empty for a plugin that ships none.
    /// </summary>
    /// <remarks>
    /// The endpoint serving a catalog picks its file from this list rather than building a path
    /// from the request, so a caller's locale can only ever name a file the plugin shipped.
    /// </remarks>
    public static IReadOnlyDictionary<string, string> Find(LoadedPlugin plugin)
    {
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(plugin.Directory))
        {
            return found;
        }
        var directory = LocalesDirectory(plugin);
        if (!Directory.Exists(directory))
        {
            return found;
        }
        foreach (var file in Directory.EnumerateFiles(directory, "*.json"))
        {
            var locale = Path.GetFileNameWithoutExtension(file);
            if (IsLocale(locale))
            {
                found[locale] = file;
            }
        }
        return found;
    }

    /// <summary>
    /// A short hash of a catalog's content, for its URL. A changed file is a new URL, so a browser
    /// can keep each one for good, as it does a plugin's bundles.
    /// </summary>
    public static string Fingerprint(string file) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))[..12].ToLowerInvariant();
}
