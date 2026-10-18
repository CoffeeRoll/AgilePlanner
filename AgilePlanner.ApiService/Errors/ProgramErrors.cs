using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What adding a project to a program is refused for.
/// </summary>
public static class ProgramErrors
{
    public static ApiError NotAProgram() => new(
        "programs.notAProgram",
        "Children can only be added to a program.");

    public static ApiError InvalidChild() => new(
        "programs.invalidChild",
        "Invalid child project.");

    public static ApiError AlreadyChild() => new(
        "programs.alreadyChild",
        "That project is already a child of this program.");

    public static ApiError HasAnotherParent() => new(
        "programs.hasAnotherParent",
        "That project already has a parent program.");

    public static ApiError WouldCycle() => new(
        "programs.wouldCycle",
        "That would create a cycle in the program hierarchy.");
}
