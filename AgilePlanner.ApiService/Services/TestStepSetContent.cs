namespace AgilePlanner.ApiService.Services;

/// <summary>
/// One step as a reusable step set stores it, inside the set's JSON.
/// </summary>
internal sealed record TestStepSetContent(
    string? Description, string? ExpectedResult, string? Notes, string? ImageDataUrl);
