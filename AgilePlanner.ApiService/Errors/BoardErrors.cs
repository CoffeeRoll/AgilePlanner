using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What a board, or a change to its columns, is refused for.
/// </summary>
public static class BoardErrors
{
    public static ApiError TooFewColumns() => new(
        "boards.tooFewColumns",
        "A board needs at least two columns.");

    public static ApiError ProjectIdRequired() => new(
        "boards.projectIdRequired",
        "A projectId is required.");
}
