using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What a request is refused for before any controller sees it.
/// </summary>
public static class RequestErrors
{
    public static ApiError TooMany() => new(
        "requests.tooMany",
        "Too many requests. Slow down and try again shortly.");
}
