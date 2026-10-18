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
}
