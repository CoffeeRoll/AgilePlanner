using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What a change to a sprint is refused for.
/// </summary>
public static class SprintErrors
{
    public static ApiError DatesRequiredToActivate() => new(
        "sprints.datesRequiredToActivate",
        "Start and end dates are required before a sprint can be activated.");

    public static ApiError BatchSize(int max) => new(
        "sprints.batchSize",
        $"Between 1 and {max} sprints can be created at once.",
        ("count", max));

    public static ApiError BatchProjects() => new(
        "sprints.batchProjects",
        "Sprints created together must all be in one project.");
}
