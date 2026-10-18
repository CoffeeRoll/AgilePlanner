using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// What an export, or an import, of a project's tasks is refused for.
/// </summary>
public static class TransferErrors
{
    public static ApiError ProjectGone() => new(
        "transfer.projectGone",
        "That project no longer exists.");

    public static ApiError TooManyToExport(int count, int max) => new(
        "transfer.tooManyToExport",
        $"That selection holds {count} items, and an import accepts at most {max}. " +
        "Export it in smaller pieces - a sprint or an epic at a time.",
        ("count", count),
        ("max", max));

    public static ApiError NotAnExport() => new(
        "transfer.notAnExport",
        "That is not an AgilePlanner export file.");
}
