using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What linking two cards is refused for.
/// </summary>
public static class CardLinkErrors
{
    public static ApiError CannotLink() => new(
        "cardLinks.cannotLink",
        "Cards must exist, be different, and not already be linked.");
}
