using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What a change to a project, or to its members, is refused for.
/// </summary>
public static class ProjectErrors
{
    public static ApiError TypeIsFixed() => new(
        "projects.typeIsFixed",
        "A project can't be converted to or from a program.");

    public static ApiError CannotChangeRole() => new(
        "projects.cannotChangeRole",
        "Cannot change role (member not found or would leave the project without an admin).");

    public static ApiError CannotRemoveMember() => new(
        "projects.cannotRemoveMember",
        "Cannot remove member (not found or last admin).");

    /// <summary>
    /// Answered as a 404: adding a member names a user who is not in the directory.
    /// </summary>
    public static ApiError UserNotFound() => new(
        "projects.userNotFound",
        "User not found");
}
