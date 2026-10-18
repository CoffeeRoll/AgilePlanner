using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What listing or recording a test run is refused for.
/// </summary>
public static class TestRunErrors
{
    public static ApiError ScopeRequired() => new(
        "testRuns.scopeRequired",
        "A scope is required: testPlanId or projectId.");

    /// <summary>
    /// Answered as a 409: the run is not wrong, it is finished, and reopening it is the way on.
    /// </summary>
    public static ApiError Complete() => new(
        "testRuns.complete",
        "This test run is complete. Reopen it before changing step results.");
}
