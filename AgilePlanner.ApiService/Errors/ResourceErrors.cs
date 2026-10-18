using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What resolving something pasted into a reference is refused for.
/// </summary>
public static class ResourceErrors
{
    public static ApiError NoProvider() => new(
        "resources.noProvider",
        "No provider could resolve that input.");

    /// <summary>
    /// For a card or a requirement, whose references name work items.
    /// </summary>
    public static ApiError Unresolved() => new(
        "resources.unresolved",
        "Nothing could resolve that input. Try a URL from a connected tool, a work item ref like " +
        "AGP-42, or any http(s) link.");

    /// <summary>
    /// For a test plan, whose references also name requirements and tests.
    /// </summary>
    public static ApiError UnresolvedAnyRef() => new(
        "resources.unresolvedAnyRef",
        "Nothing could resolve that input. Try a URL from a connected tool, a ref like " +
        "AGP-42 / REQ-7 / TST-3, or any http(s) link.");
}
