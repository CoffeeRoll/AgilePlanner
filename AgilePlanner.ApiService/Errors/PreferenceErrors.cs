using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What saving a user's preferences is refused for.
/// </summary>
public static class PreferenceErrors
{
    /// <param name="supported">The supported locales, already joined. The refused value is never echoed.</param>
    public static ApiError UnsupportedLanguage(string supported) => new(
        "preferences.unsupportedLanguage",
        $"That language is not supported. Supported: {supported}.",
        ("supported", supported));
}
