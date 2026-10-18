namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What a change to a project, or to its members, is refused for.
/// </summary>
public static class ProjectErrors
{
    public static ApiError TypeIsFixed() => new(
        "projects.typeIsFixed",
        "A project can't be converted to or from a program.");
}
