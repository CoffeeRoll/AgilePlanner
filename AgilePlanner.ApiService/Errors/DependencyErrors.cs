using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What a dependency graph request is refused for.
/// </summary>
public static class DependencyErrors
{
    public static ApiError BadScope() => new(
        "dependencies.badScope",
        "Pick a card, a sprint, a container or the backlog to show.");

    public static ApiError ScopeNotFound() => new(
        "dependencies.scopeNotFound",
        "That card or sprint is not in this project.");
}
